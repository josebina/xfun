@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist bin mkdir bin
"%CSC%" /nologo /codepage:65001 /optimize+ /out:bin\Tests.exe /r:System.Drawing.dll tests\Tests.cs src\Model.cs src\Detection.cs src\Placement.cs src\PowerPoint.cs src\Windows.cs src\LocalEdges.cs src\Appearance.cs /r:System.Windows.Forms.dll || exit /b 1
bin\Tests.exe || exit /b 1
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu /win32icon:timer.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:bin\TalkTimer.exe src\*.cs || exit /b 1
copy /y TalkTimer.exe.config bin\
copy /y README.md bin\
copy /y TESTING.md bin\
copy /y EnableAutoStart.cmd bin\
