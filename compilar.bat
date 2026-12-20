@echo off
setlocal
cd /d "%~dp0" || goto erro_pasta

where dotnet >nul 2>&1 || goto sem_sdk
dotnet --list-sdks | findstr /b "10." >nul || goto sem_sdk

echo Compilando o SOLARIS (feche o SOLARIS se ele estiver aberto)...
dotnet publish "src\Solaris.App\Solaris.App.csproj" -c Release -o "builds\Solaris" > "compilacao.log" 2>&1
if errorlevel 1 goto falhou
dotnet publish "src\Solaris.Elevated\Solaris.Elevated.csproj" -c Release -o "builds\Solaris" >> "compilacao.log" 2>&1
if errorlevel 1 goto falhou

echo.
echo Pronto. Abrindo o SOLARIS...
start "" "builds\Solaris\Solaris.exe"
pause
exit /b 0

:falhou
type "compilacao.log"
echo.
echo A compilacao falhou. Envie o arquivo compilacao.log no chat.
pause
exit /b 1

:sem_sdk
echo O SDK do .NET 10 nao foi encontrado.
echo Instale por: https://dotnet.microsoft.com/download/dotnet/10.0
echo Depois feche esta janela e rode o compilar.bat de novo.
pause
exit /b 1

:erro_pasta
echo Nao foi possivel abrir a pasta do projeto.
pause
exit /b 1
