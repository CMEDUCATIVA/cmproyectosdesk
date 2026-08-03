@echo off
rem Genera la version distribuible de CMPROYECTOSDESK:
rem   artifacts\portable\CMPROYECTOSDESK.exe      ejecutable autonomo, sin dependencias
rem   artifacts\CMPROYECTOSDESK-1.0.0-instalador.exe   instalador, si Inno Setup esta disponible

setlocal
cd /d "%~dp0"

set PORTABLE=artifacts\portable
set ISCC="C:\Program Files (x86)\Inno Setup 6\ISCC.exe"

echo.
echo === Cerrando instancias en ejecucion ===
taskkill /IM CMPROYECTOSDESK.exe /F >nul 2>&1

echo.
echo === Pruebas ===
dotnet test CMPROYECTOSDESK.sln -c Release --nologo -v q
if errorlevel 1 (
    echo.
    echo Hay pruebas que fallan. No se publica nada.
    pause
    exit /b 1
)

echo.
echo === Publicando ejecutable autonomo ===
rem Autonomo y de archivo unico: se ejecuta en un Windows sin .NET instalado.
rem
rem No se recorta el ensamblado (PublishTrimmed) a proposito: WPF usa reflexion para
rem resolver los estilos y el recorte rompe la interfaz de formas dificiles de detectar.
rem
rem EnableCompressionInSingleFile va DESACTIVADO tambien a proposito. Medido en este
rem equipo, activarlo reduce el archivo de 181 a 76 MB pero mas que dobla la memoria en
rem reposo -de 86 a 183 MB privados- porque el arranque descomprime todo a memoria.
rem CMPROYECTOSDESK vive residente todo el dia, asi que la memoria pesa mas que el tamano del
rem archivo; y el instalador vuelve a comprimirlo con LZMA2, de modo que lo que descarga
rem el usuario apenas cambia.
if exist "%PORTABLE%" rmdir /s /q "%PORTABLE%"

dotnet publish src\CMPROYECTOSDESK.App\CMPROYECTOSDESK.App.csproj ^
    -c Release ^
    -r win-x64 ^
    --self-contained true ^
    -p:PublishSingleFile=true ^
    -p:IncludeNativeLibrariesForSelfExtract=true ^
    -p:EnableCompressionInSingleFile=false ^
    -p:DebugType=none ^
    -o "%PORTABLE%" ^
    --nologo
if errorlevel 1 (
    echo.
    echo La publicacion ha fallado.
    pause
    exit /b 1
)

echo.
echo === Instalador ===
if exist %ISCC% (
    %ISCC% /Q "instalador\CMPROYECTOSDESK.iss"
    if errorlevel 1 (
        echo El instalador ha fallado, pero la version portable esta lista.
    ) else (
        echo Instalador generado en artifacts\
    )
) else (
    echo Inno Setup no esta instalado; se omite el instalador.
    echo Descargalo de https://jrsoftware.org/isdl.php y vuelve a ejecutar este archivo.
)

echo.
echo === Listo ===
dir /b artifacts
echo.
dir "%PORTABLE%\CMPROYECTOSDESK.exe" | find "CMPROYECTOSDESK.exe"
echo.
pause
