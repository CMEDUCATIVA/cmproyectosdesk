@echo off
rem Compila y lanza CMPROYECTOSDESK SUELTO del terminal.
rem "dotnet run" ata la aplicacion a la ventana de consola: al cerrarla, CMPROYECTOSDESK muere.
rem Con "start" el proceso queda independiente, como cualquier programa de bandeja.

cd /d "%~dp0"

set EXE=src\CMPROYECTOSDESK.App\bin\Debug\net9.0-windows10.0.19041.0\win-x64\CMPROYECTOSDESK.exe

echo Cerrando cualquier instancia anterior...
taskkill /IM CMPROYECTOSDESK.exe /F >nul 2>&1

echo Compilando...
dotnet build CMPROYECTOSDESK.sln -c Debug -v q --nologo
if errorlevel 1 (
    echo.
    echo La compilacion ha fallado. Revisa los errores de arriba.
    pause
    exit /b 1
)

echo Iniciando CMPROYECTOSDESK...
start "" "%EXE%"

echo.
echo CMPROYECTOSDESK esta en marcha. Busca el icono azul en el area de notificacion.
echo Para abrir el panel: raton al borde izquierdo, Ctrl+Alt+Espacio, o clic en el icono.
echo Esta ventana ya se puede cerrar sin que CMPROYECTOSDESK se cierre.
timeout /t 6 >nul
