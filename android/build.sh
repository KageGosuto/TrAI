#!/bin/bash
# Builds TrAI.apk with the Android tools packaged by Ubuntu:
#   apt install aapt apksigner zipalign dalvik-exchange openjdk-21-jdk-headless
# ANDROID_JAR can be a platform android.jar from an Android SDK; without one, the full framework jar on Maven Central is used.
# KEYSTORE must be kept: Android only installs an update that is signed with the same key.
set -e; cd "$(dirname "$0")"; B=build; rm -rf $B; mkdir -p $B/{gen,classes}
JAR=${ANDROID_JAR:-$HOME/.cache/trai/android-all-14.jar}
[ -f "$JAR" ] || { mkdir -p "$(dirname "$JAR")"; curl -sfL -o "$JAR" https://repo.maven.apache.org/maven2/org/robolectric/android-all/14-robolectric-10818077/android-all-14-robolectric-10818077.jar; }
cp ../shared/update.txt assets/update.txt
aapt package -f -m -J $B/gen -M AndroidManifest.xml -S res -A assets -I "$JAR" -0 arsc -F $B/raw.apk
javac -nowarn --release 8 -classpath "$JAR" -d $B/classes $(find src $B/gen -name '*.java')
dalvik-exchange --dex --min-sdk-version=26 --output=$B/classes.dex $B/classes
(cd $B && aapt add raw.apk classes.dex >/dev/null)
zipalign -f 4 $B/raw.apk $B/aligned.apk
KEYSTORE=${KEYSTORE:-$HOME/.cache/trai/trai.jks}; PASS=${KEYSTORE_PASS:-android}
[ -f "$KEYSTORE" ] || keytool -genkeypair -keystore "$KEYSTORE" -storepass "$PASS" -alias trai -keyalg RSA -keysize 3072 -validity 12000 -dname "CN=TrAI" 2>/dev/null
apksigner sign --ks "$KEYSTORE" --ks-pass "pass:$PASS" --min-sdk-version 26 --out $B/TrAI.apk $B/aligned.apk
apksigner verify --min-sdk-version 26 -v $B/TrAI.apk | head -4; ls -l $B/TrAI.apk
