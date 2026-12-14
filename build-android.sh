#!/usr/bin/env bash
set -e
SDK="/c/Users/denis/AppData/Local/Android/Sdk"
BT="$SDK/build-tools/35.0.0"
PLAT="$SDK/platforms/android-34/android.jar"
SRC="ParkBrowser-Android/app/src/main"
OUT="build/android-final"
rm -rf "$OUT"; mkdir -p "$OUT/classes" "$OUT/gen"
echo "[1/6] aapt2 compile resources"
"$BT/aapt2.exe" compile --dir "$SRC/res" -o "$OUT/res.zip"
echo "[2/6] aapt2 link"
"$BT/aapt2.exe" link -o "$OUT/app-unsigned.apk" -I "$PLAT" \
  --manifest "$SRC/AndroidManifest.xml" --auto-add-overlay \
  --min-sdk-version 26 --target-sdk-version 34 --version-code 1 --version-name 0.0.1-alpha \
  "$OUT/res.zip"
echo "[3/6] javac"
javac -encoding UTF-8 -source 17 -target 17 -cp "$PLAT" -d "$OUT/classes" \
  $(find "$SRC/java" -name "*.java")
echo "[4/6] jar + d8 dex"
jar cf "$OUT/classes.jar" -C "$OUT/classes" .
mkdir -p "$OUT/dexout"
"$BT/d8.bat" --output "$OUT/dexout" --min-api 26 "$OUT/classes.jar"
echo "[5/6] add assets + dex to apk (python zip)"
python -c "
import zipfile, pathlib
out=pathlib.Path('$OUT'); apk=out/'app-unsigned.apk'
with zipfile.ZipFile(apk,'a',zipfile.ZIP_DEFLATED) as z:
    for f in pathlib.Path('$SRC/assets').rglob('*'):
        if f.is_file(): z.write(f,'assets/'+f.relative_to('$SRC/assets').as_posix())
    z.write(out/'dexout/classes.dex','classes.dex')
print('apk packed', apk.stat().st_size)
"
echo "[6/6] zipalign + sign (debug)"
"$BT/zipalign.exe" -f 4 "$OUT/app-unsigned.apk" "$OUT/app-aligned.apk"
KS="/c/Users/denis/.android/debug.keystore"
if [ ! -f "$KS" ]; then echo "!! debug keystore not found, generating"; keytool -genkeypair -v -keystore "$KS" -storepass android -alias androiddebugkey -keypass android -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=Android Debug,O=Android,C=US"; fi
"$BT/apksigner.bat" sign --ks "$KS" --ks-pass pass:android --key-pass pass:android \
  --out "ParkBrowser-Android/ParkBrowser.apk" "$OUT/app-aligned.apk"
"$BT/apksigner.bat" verify --print-certs "ParkBrowser-Android/ParkBrowser.apk" | head -3
ls -lh "ParkBrowser-Android/ParkBrowser.apk"
