# Eigenes Zertifikat zum Signieren, nur für dieses Projekt.
#
# macOS merkt sich den Festplattenvollzugriff zusammen mit der Signatur der App. Ohne Zertifikat (ad hoc) gilt er nur
# für genau diese eine Fassung: Nach jedem Update steht der Schalter weiter auf „an“, der Zugriff ist aber weg.
# Mit einem gleichbleibenden Zertifikat bleibt die Freigabe erhalten. Eine Beglaubigung durch Apple ersetzt es nicht.
#
# Das Zertifikat liegt im Ordner „Signatur“ in einem eigenen Schlüsselbund. Es ist nirgends als vertrauenswürdig
# eingetragen, der Anmeldeschlüsselbund bleibt unberührt. Den Ordner nicht weitergeben und nicht löschen:
# Mit einem neuen Zertifikat muss jeder den Zugriff einmal neu erlauben.
open_signature() {
  local folder="${PWD:h}/Signatur" work
  SIGN_CHAIN="$folder/AbuCleaner.keychain-db"
  if [[ ! -f "$SIGN_CHAIN" ]]; then
    [[ ! -e "$folder" ]] || { echo "Im Ordner „Signatur“ fehlt der Schlüsselbund. Bitte prüfen." >&2; exit 1; }
    echo "Neues Zertifikat zum Signieren wird angelegt: Signatur/"
    (umask 077; mkdir "$folder"; /usr/bin/openssl rand -hex 24 > "$folder/kennwort")
    work=$(mktemp -d); chmod 700 "$work"
    printf '%s\n' '[req]' 'distinguished_name=dn' 'x509_extensions=v3' 'prompt=no' '[dn]' 'CN=Abu Cleaner' '[v3]' \
      'basicConstraints=critical,CA:false' 'keyUsage=critical,digitalSignature' 'extendedKeyUsage=critical,codeSigning' > "$work/angaben"
    /usr/bin/openssl req -x509 -newkey rsa:2048 -sha256 -days 7300 -nodes -config "$work/angaben" -keyout "$work/k.pem" -out "$folder/zertifikat.pem" 2>/dev/null
    /usr/bin/openssl pkcs12 -export -inkey "$work/k.pem" -in "$folder/zertifikat.pem" -name "Abu Cleaner" -passout "file:$folder/kennwort" -out "$work/k.p12"
    security create-keychain -p "$(<"$folder/kennwort")" "$SIGN_CHAIN"
    security import "$work/k.p12" -k "$SIGN_CHAIN" -P "$(<"$folder/kennwort")" -T /usr/bin/codesign > /dev/null
    security set-key-partition-list -S apple-tool:,apple: -s -k "$(<"$folder/kennwort")" "$SIGN_CHAIN" > /dev/null
    rm -rf "$work"
  fi
  security unlock-keychain -p "$(<"$folder/kennwort")" "$SIGN_CHAIN"
  SIGN_ID=$(/usr/bin/openssl x509 -in "$folder/zertifikat.pem" -noout -fingerprint -sha1 | cut -d= -f2 | tr -d : | tr A-F a-f)
}
