#!/bin/bash
# Tries TrAI on a running Android device or emulator, in the small chat app beside this script. Needs ANDROID_JAR and the tools build.sh uses.
set -e; cd "$(dirname "$0")"; OUT=${1:-shots}; mkdir -p "$OUT" b/c; bad=0
ok() { if [ "$1" = 0 ]; then echo "ok   $2"; else echo "FAIL $2"; bad=1; fi; }
aapt package -f -M AndroidManifest.xml -I "$ANDROID_JAR" -F b/raw.apk; javac -nowarn --release 8 -classpath "$ANDROID_JAR" -d b/c src/Chat.java; dalvik-exchange --dex --min-sdk-version=26 --output=b/classes.dex b/c; (cd b && aapt add raw.apk classes.dex >/dev/null); zipalign -f 4 b/raw.apk b/al.apk
[ -f b/k.jks ] || keytool -genkeypair -keystore b/k.jks -storepass android -alias k -keyalg RSA -validity 1000 -dname CN=test 2>/dev/null; apksigner sign --ks b/k.jks --ks-pass pass:android --min-sdk-version 26 --out b/chat.apk b/al.apk
adb install -r b/chat.apk; adb install -r ../../build/TrAI.apk; adb logcat -c
adb shell settings put secure enabled_accessibility_services app.trai.translator/.TypeService; adb shell settings put secure accessibility_enabled 1; sleep 3
snap() { adb exec-out screencap -p > "$OUT/$1.png"; echo "picture $1 $(convert "$OUT/$1.png" -resize 360x -quality 70 jpg:- | base64 -w0)"; }; card() { adb shell dumpsys window windows | grep -c "TrAI: what they wrote" || true; }
adb shell am start -n app.trai.translator/.MainActivity; sleep 4; snap app; adb shell am start -n com.example.chat/.Chat; sleep 4
[ "$(card)" = 0 ]; ok $? "an app it does not know is left alone at first" || true
adb shell input text "see%syou%stonight"; sleep 6; snap typed; adb shell input keyevent 66; sleep 3; snap sent; S=$(adb logcat -d -s CHAT | grep SENT | tail -1); echo "$S"
echo "$S" | grep -q "see you tonight" && r=1 || r=0; [ -n "$S" ] || r=1; ok $r "my message went out translated"
r=1; for i in 1 2 3 4 5 6 7 8; do [ "$(card)" != 0 ] && { r=0; break; }; sleep 2; done; ok $r "their messages show up in my language"; sleep 6; snap card
adb shell input text "good%smorning%smy%sfriend"; sleep 5; adb shell input keyevent 66; sleep 2; S=$(adb logcat -d -s CHAT | grep SENT | tail -1); echo "$S"; echo "$S" | grep -qi "buenos d" && r=0 || r=1; ok $r "a second message is translated too"
adb logcat -d | grep -E "AndroidRuntime.*(FATAL|app.trai)|FATAL EXCEPTION" && ok 1 "no crash" || ok 0 "no crash"
adb logcat -d -s TRAIDBG | tail -80; exit $bad
