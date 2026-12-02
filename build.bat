@echo off
set CSC="C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist %CSC% (
    echo Could not find .NET Framework 4.x compiler.
    pause
    exit /b 1
)

set ICON_FLAG=
if exist folio.ico set ICON_FLAG=/win32icon:folio.ico

%CSC% /nologo /target:winexe /platform:anycpu /optimize+ %ICON_FLAG% /out:FolioRT.exe FolioRT.cs
if %ERRORLEVEL% EQU 0 (
    echo Build succeeded! Created FolioRT.exe
) else (
    echo Build failed.
)
pause
