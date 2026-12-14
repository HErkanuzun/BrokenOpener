#!/bin/sh
# Testleri derler ve calistirir: tests/run.sh <disk ornekleri> <arsiv ornekleri> <bos calisma klasoru>
cd "$(dirname "$0")/.." || exit 1
mkdir -p "$3/bin/7zip" && cp 7zip/* "$3/bin/7zip/"
/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe -nologo -codepage:65001 -platform:x64 -warn:4 -out:"$(cygpath -w "$3/bin/Tests.exe")" \
  -win32manifest:src\\app.manifest \
  -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Core.dll -r:System.Security.dll -r:Microsoft.VisualBasic.dll \
  tests\\Tests.cs $(ls src/*.cs | grep -vE 'Program|Plugin|MainForm|Browse|Cards' | sed 's#/#\\#') || exit 1
BROKENOPENER_HOME="$(cygpath -w "$3/home")" "$3/bin/Tests.exe" "$(cygpath -w "$1")" "$(cygpath -w "$2")" "$(cygpath -w "$3")"
