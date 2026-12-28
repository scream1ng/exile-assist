#!/usr/bin/env bash
# Run once per Mac. Adds a private signing certificate to the login keychain so that every build
# looks like the same app to macOS and Screen Recording stays allowed.
set -euo pipefail
name="Exile Assist Local Signing"
if security find-certificate -c "$name" >/dev/null 2>&1; then echo "Already set up"; exit 0; fi
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
cat >"$tmp/cert.conf" <<CONF
[req]
distinguished_name=dn
x509_extensions=ext
prompt=no
[dn]
CN=$name
[ext]
basicConstraints=critical,CA:false
keyUsage=critical,digitalSignature
extendedKeyUsage=critical,codeSigning
CONF
pass=$(uuidgen)
/usr/bin/openssl req -x509 -newkey rsa:2048 -nodes -days 7300 -config "$tmp/cert.conf" -keyout "$tmp/key.pem" -out "$tmp/cert.pem" 2>/dev/null
/usr/bin/openssl pkcs12 -export -inkey "$tmp/key.pem" -in "$tmp/cert.pem" -name "$name" -passout "pass:$pass" -out "$tmp/id.p12"
security import "$tmp/id.p12" -k "$(security default-keychain | tr -d ' "')" -P "$pass" -x -T /usr/bin/codesign
echo "Added \"$name\" to your keychain"
