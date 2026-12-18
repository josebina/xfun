#!/bin/sh
set -eu
cd "$(dirname "$0")"
mkdir -p bin
mcs -optimize+ -out:bin/Tests.exe tests/Tests.cs src/Model.cs
mono bin/Tests.exe
mcs -target:winexe -platform:anycpu -optimize+ -win32icon:timer.ico -out:bin/TalkTimer.exe -r:System.Windows.Forms -r:System.Drawing src/*.cs
cp TalkTimer.exe.config README.md TESTING.md bin/
