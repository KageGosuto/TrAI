# TrAI chat translator
Type in your language, and the chat box fills with theirs. A Windows program and an Android app that translate what you write, as you write it, in Discord, web chats and any other text box. In chats, they also show what the other person writes in your language.

By **Shaun Rustage**. Open source under the [MIT License](LICENSE): use it and change it freely, all i ask is to give Shaun Rustage(me) credit.

## Get it
Download from the [latest release](../../releases/latest).
- **Windows 10 or 11:** `TrAI.exe`. It needs no installer. Windows may warn about an unknown publisher the first time: choose More info, then Run anyway.
- **Android 8 or newer:** `TrAI.apk`. Allow your browser to install apps when asked, then turn on TrAI in accessibility settings.

After that, both apps update themselves. You can turn that off in the app.

## What leaves your device
While TrAI is on, what you type in any text box is sent to the translation service you chose. In chats, the messages you receive are sent too, so they can be shown in your language. You can switch that part off. Passwords, web addresses and command windows are skipped. TrAI saves none of it. The power button stops it completely.

## The code
- `windows/` C# for .NET Framework 4.8, which is part of Windows. Build with `dotnet build -c Release`; test with `tests/build.sh`.
- `android/` Java, no libraries. Build with `./build.sh`. `tests/LogicTest.java` is plain Java; `tests/AppTest.java` needs Robolectric.
- `shared/` the language list, icon, typeface and the address and public key for updates.

The Windows `FAKE` build constant replaces the network with a stand-in for end-to-end tests.

## Publishing an update
`KEYS=/path/to/keys ./release.sh 1.3.0 "What changed"` builds both apps, signs the description of the release and publishes it. Installed copies check every few hours and accept only a newer version, signed with that key, whose file matches its checksum. The keys are never in this repository. If you fork TrAI, make your own keys and change `shared/update.txt`.

## Credits
The typeface is Bricolage Grotesque, under the SIL Open Font License (`shared/fonts/OFL.txt`).
