@echo off
rem Compila GameBar.exe con el compilador que ya trae Windows (.NET Framework 4.8)
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (echo No se encuentra %CSC% & pause & exit /b 1)
cd /d "%~dp0src"
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /win32icon:app.ico /out:..\GameBar.exe /resource:JakartaBarra-BoldItalic.ttf,JakartaBold /resource:JakartaBarra-ExtraBoldItalic.ttf,JakartaXBold /resource:logo128.png,Logo /resource:app.ico,AppIcon /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll *.cs
if errorlevel 1 (pause & exit /b 1)
echo Listo: GameBar.exe
