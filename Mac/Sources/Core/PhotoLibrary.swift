import AppKit
import Photos
import os

/// Ein Foto oder Video der Mediathek. Alles stammt aus der Mediathek selbst, nichts ist geschätzt.
struct LibraryPhoto: Identifiable, Hashable, Sendable {
    enum Kind: Sendable { case photo, live, screenshot, video }
    let id: String
    let kind: Kind
    let taken: Date?
    let width: Int
    let height: Int
    var seconds: Double = 0
    /// Alle Teile zusammen, bei Live Photos auch der Film. Fehlt, solange die Mediathek die Größe nicht kennt.
    var bytes: Int64?
    var isFavorite = false
    var pixels: Int { width * height }
}

/// Zugang zur Mediathek. Die Oberfläche und die Prüfungen kennen nur diese Schnittstelle.
protocol PhotoLibrary: Sendable {
    /// Fragt beim ersten Mal über macOS nach. `false`: nicht erlaubt.
    func requestAccess() async -> Bool
    /// Immer die ganze Sammlung.
    func photos(meter: ScanMeter) throws -> [LibraryPhoto]
    /// Kleine Fassung, die schon auf dem Mac liegt. Lädt nichts aus iCloud.
    func thumbnail(_ id: String, size: Int) async -> CGImage?
    /// Zum Ansehen: sofort, was da ist, danach die scharfe Fassung. Fehlt sie auf dem Mac, kommt sie aus iCloud.
    func previews(_ id: String, size: Int) -> AsyncStream<CGImage>
    /// Löscht auf allen Geräten und nennt, was danach wirklich weg ist. Wirft `CancellationError`, wenn die Rückfrage von macOS abgelehnt wurde.
    func delete(_ ids: [String]) async throws -> Set<String>
}

/// Die Mediathek der Fotos-App, bei eingeschalteten iCloud-Fotos also die in iCloud.
final class SystemPhotoLibrary: PhotoLibrary {
    private let assets = OSAllocatedUnfairLock(initialState: [String: PHAsset]())

    func requestAccess() async -> Bool {
        let status = await PHPhotoLibrary.requestAuthorization(for: .readWrite)
        return status == .authorized || status.rawValue == 4 // begrenzte Auswahl
    }

    func photos(meter: ScanMeter) throws -> [LibraryPhoto] {
        meter.update { $0.phase = P("Listing photos and videos", "Fotos und Videos erfassen") }
        let fetched = PHAsset.fetchAssets(with: nil)
        var found: [PHAsset] = []
        fetched.enumerateObjects { asset, _, _ in if asset.mediaType == .image || asset.mediaType == .video { found.append(asset) } }
        let all = found, total = all.count
        // Manche Bildschirmfotos kennt Fotos nur über sein eigenes Album.
        let albums = PHAssetCollection.fetchAssetCollections(with: .smartAlbum, subtype: .smartAlbumScreenshots, options: nil)
        var screens = Set<String>()
        albums.enumerateObjects { album, _, _ in PHAsset.fetchAssets(in: album, options: nil).enumerateObjects { asset, _, _ in screens.insert(asset.localIdentifier) } }
        let screenshots = screens
        assets.withLock { $0 = Dictionary(all.map { ($0.localIdentifier, $0) }, uniquingKeysWith: { a, _ in a }) }
        var result: [LibraryPhoto] = []
        for start in stride(from: 0, to: total, by: 256) {
            try Task.checkCancellation()
            let batch = Array(all[start..<min(total, start + 256)]), slots = Slots<LibraryPhoto>(batch.count)
            DispatchQueue.concurrentPerform(iterations: batch.count) { index in autoreleasepool { slots.set(index, Self.describe(batch[index], screenshots)) } }
            result += slots.values
            let count = result.count
            meter.update { $0.files = count; $0.fraction = Double(count) / Double(total) }
        }
        return result
    }

    private static func describe(_ asset: PHAsset, _ screenshots: Set<String>) -> LibraryPhoto {
        let kind: LibraryPhoto.Kind = asset.mediaType == .video ? .video : asset.mediaSubtypes.contains(.photoScreenshot) || screenshots.contains(asset.localIdentifier) ? .screenshot : asset.mediaSubtypes.contains(.photoLive) ? .live : .photo
        return LibraryPhoto(id: asset.localIdentifier, kind: kind, taken: asset.creationDate, width: asset.pixelWidth, height: asset.pixelHeight,
                            seconds: asset.duration, bytes: bytes(asset), isFavorite: asset.isFavorite)
    }

    /// `dataSize` gibt es ab macOS 27. Ältere Fassungen führen denselben Wert als `fileSize`, dort nicht dokumentiert, deshalb nur nach Rückfrage.
    private static let sizeKey = ["dataSize", "fileSize"].first { PHAssetResource.instancesRespond(to: Selector($0)) }

    /// Fehlt die Größe eines Teils, gilt sie als unbekannt. Reine Bearbeitungsangaben zählen nur mit, wenn ihre Größe bekannt ist.
    private static func bytes(_ asset: PHAsset) -> Int64? {
        guard let sizeKey else { return nil }
        let parts = PHAssetResource.assetResources(for: asset)
        var sum: Int64 = 0
        for part in parts {
            if let size = (part.value(forKey: sizeKey) as? NSNumber)?.int64Value, size > 0 { sum += size }
            else if part.type != .adjustmentData { return nil }
        }
        return sum > 0 ? sum : nil
    }

    func previews(_ id: String, size: Int) -> AsyncStream<CGImage> {
        AsyncStream(bufferingPolicy: .bufferingNewest(1)) { continuation in
            guard let asset = assets.withLock({ $0[id] }) else { return continuation.finish() }
            let options = PHImageRequestOptions()
            options.isNetworkAccessAllowed = true
            options.deliveryMode = .opportunistic // erst grob, dann in der gewünschten Güte
            options.resizeMode = .exact
            let request = PHImageManager.default().requestImage(for: asset, targetSize: CGSize(width: size, height: size), contentMode: .aspectFit, options: options) { image, info in
                if let image = image?.cgImage(forProposedRect: nil, context: nil, hints: nil) { continuation.yield(image) }
                if info?[PHImageResultIsDegradedKey] as? Bool != true { continuation.finish() }
            }
            // Aus dem Bild gescrollt: nicht weiter laden.
            continuation.onTermination = { if case .cancelled = $0 { PHImageManager.default().cancelImageRequest(request) } }
        }
    }

    func thumbnail(_ id: String, size: Int) async -> CGImage? {
        guard let asset = assets.withLock({ $0[id] }) else { return nil }
        let options = PHImageRequestOptions()
        options.isNetworkAccessAllowed = false
        options.deliveryMode = .fastFormat // genau eine Antwort, notfalls in geringerer Güte
        options.resizeMode = .fast
        let isAnswered = OSAllocatedUnfairLock(initialState: false)
        return await withCheckedContinuation { continuation in
            @Sendable func answer(_ image: CGImage?) {
                if isAnswered.withLock({ was in defer { was = true }; return !was }) { continuation.resume(returning: image) }
            }
            let request = PHImageManager.default().requestImage(for: asset, targetSize: CGSize(width: size, height: size), contentMode: .aspectFit, options: options) { image, _ in
                answer(image?.cgImage(forProposedRect: nil, context: nil, hints: nil))
            }
            // Bleibt die Antwort aus, geht es ohne Bild weiter.
            DispatchQueue.global().asyncAfter(deadline: .now() + 15) {
                guard !isAnswered.withLock({ $0 }) else { return }
                PHImageManager.default().cancelImageRequest(request)
                answer(nil)
            }
        }
    }

    func delete(_ ids: [String]) async throws -> Set<String> {
        var doomed: [PHAsset] = []
        PHAsset.fetchAssets(withLocalIdentifiers: ids, options: nil).enumerateObjects { asset, _, _ in if asset.canPerform(.delete) { doomed.append(asset) } }
        let allowed = doomed
        if !allowed.isEmpty {
            do { try await PHPhotoLibrary.shared().performChanges { PHAssetChangeRequest.deleteAssets(allowed as NSArray) } }
            catch let error as PHPhotosError where error.code == .userCancelled { throw CancellationError() }
        }
        var left = Set<String>()
        PHAsset.fetchAssets(withLocalIdentifiers: ids, options: nil).enumerateObjects { asset, _, _ in left.insert(asset.localIdentifier) }
        let gone = Set(ids).subtracting(left)
        assets.withLock { for id in gone { $0[id] = nil } }
        return gone
    }
}
