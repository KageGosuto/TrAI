#!/bin/bash
# Unit tests (run on Mono) and the stand-in chat app + fake-translation build for end-to-end tests under Wine.
set -e; cd "$(dirname "$0")"; mkdir -p out; mcs=$(command -v mcs)
$mcs -langversion:latest -out:out/tests.exe Tests.cs ../src/Message.cs ../src/Translators.cs ../src/Engine.cs ../src/Native.cs ../src/Settings.cs ../src/Updater.cs ../src/Incoming.cs ../src/Reader.cs FakeGuard.cs -resource:../../shared/languages.txt,languages.txt -resource:../../shared/update.txt,update.txt -r:System.Windows.Forms -r:System.Drawing -r:System.Net.Http -r:System.Security -r:System.Web.Extensions
mono out/tests.exe
$mcs -target:winexe -out:out/discord.exe chat.cs -r:System.Windows.Forms -r:System.Drawing
