@echo off
setlocal
cd /d "%~dp0" || exit /b 1
echo Rodando o autoteste do otimizador...
echo (usa uma chave de registro e uma pasta de teste; nao altera seus ajustes)
echo.
dotnet run --project "tests\Solaris.Tests\Solaris.Tests.csproj"
echo.
pause
