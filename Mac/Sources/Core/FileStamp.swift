import Foundation

/// Fingerabdruck eines Objekts zum Zeitpunkt des Scans. Unmittelbar vor dem
/// Entfernen wird er erneut geprüft: Hat sich etwas geändert, bleibt es liegen.
struct FileStamp: Codable, Hashable, Sendable {
    let device: Int64
    let inode: UInt64
    let isDirectory: Bool
    /// Nur bei Dateien aussagekräftig; Ordner ändern sich ständig.
    let size: Int64
    let modified: Double

    init(_ info: stat) {
        device = Int64(info.st_dev)
        inode = UInt64(info.st_ino)
        isDirectory = (info.st_mode & S_IFMT) == S_IFDIR
        size = isDirectory ? 0 : Int64(info.st_size)
        modified = isDirectory ? 0 : Double(info.st_mtimespec.tv_sec) + Double(info.st_mtimespec.tv_nsec) / 1e9
    }

    init?(url: URL) {
        var info = stat()
        guard lstat(url.path, &info) == 0 else { return nil }
        self.init(info)
    }

    /// Nach dem Verschieben zwischen Ordnern bleibt die Identität gleich.
    func isSameObject(as other: FileStamp) -> Bool {
        device == other.device && inode == other.inode && isDirectory == other.isDirectory
    }
}
