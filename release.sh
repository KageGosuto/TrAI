#!/bin/bash
# Builds both apps, signs the update description and publishes them as a GitHub release. Every installed copy then updates itself.
#   KEYS=/path/to/keys ./release.sh 1.3.0 "What changed"        add --dry-run to build and sign without publishing
# KEYS holds update-private.pem, trai.jks and pass.txt. Keep that folder safe and out of this repository: without it no
# installed copy will accept an update, and anyone who has it can send one.
set -Eeuo pipefail; cd "$(dirname "$0")"
V=${1:?version, such as 1.3.0}; NOTES=${2:-TrAI $V}; DRY=${3:-}; KEYS=${KEYS:?folder with the signing keys}; REPO=$(sed -n 's/^repo=//p' shared/update.txt)
[[ $V =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "The version must look like 1.3.0"; exit 1; }
IFS=. read -r A B C <<<"$V"; CODE=$((A * 10000 + B * 100 + C)); OUT=out/$V; mkdir -p "$OUT"

# The public key inside the apps has to be the other half of the key signing this release.
HAVE=$(sed -n 's/^modulus=//p' shared/update.txt | base64 -d | od -An -tx1 | tr -d ' \n'); WANT=$(openssl rsa -in "$KEYS/update-private.pem" -noout -modulus | cut -d= -f2 | tr A-F a-f)
[ "$HAVE" = "$WANT" ] || { echo "update-private.pem does not match shared/update.txt"; exit 1; }

sed -i "s|<Version>[^<]*|<Version>$V|" windows/TrAI.csproj
sed -i "s|android:versionCode=\"[0-9]*\" android:versionName=\"[^\"]*\"|android:versionCode=\"$CODE\" android:versionName=\"$V\"|" android/AndroidManifest.xml
(cd windows && dotnet build -c Release -v q -nologo)
KEYSTORE="$(realpath "$KEYS")/trai.jks" KEYSTORE_PASS="$(cat "$KEYS/pass.txt")" bash android/build.sh
cp windows/bin/Release/net48/TrAI.exe android/build/TrAI.apk "$OUT/"

python3 - "$V" "$CODE" "$KEYS/update-private.pem" "$OUT" <<'P'
import base64, hashlib, json, os, subprocess, sys
version, code, key, out = sys.argv[1:]
def about(name): data = open(os.path.join(out, name), 'rb').read(); return {'file': name, 'sha256': hashlib.sha256(data).hexdigest(), 'size': len(data)}
payload = json.dumps({'version': version, 'tag': 'v' + version, 'windows': about('TrAI.exe'), 'android': dict(about('TrAI.apk'), code=int(code))}).encode()
sig = subprocess.run(['openssl', 'dgst', '-sha256', '-sign', key], input=payload, stdout=subprocess.PIPE, check=True).stdout
json.dump({'payload': base64.b64encode(payload).decode(), 'signature': base64.b64encode(sig).decode()}, open(os.path.join(out, 'update.json'), 'w'))
P
echo "Built $OUT"; [ "$DRY" = --dry-run ] && exit 0

# Stay a draft until every file is up, so no copy ever sees half a release.
trap 'echo "Not published. Add the three files from $OUT by hand: https://github.com/$REPO/releases/new?tag=v$V&title=TrAI+$V"' ERR
ID=$(gh api "repos/$REPO/releases" -f tag_name="v$V" -f name="TrAI $V" -f body="$NOTES" -F draft=true --jq .id)
for f in TrAI.exe TrAI.apk update.json; do gh api -X POST "https://uploads.github.com/repos/$REPO/releases/$ID/assets?name=$f" -H "Content-Type: application/octet-stream" --input "$OUT/$f" --jq '.name + " uploaded"'; done
gh api -X PATCH "repos/$REPO/releases/$ID" -F draft=false -f make_latest=true --jq .html_url
