@echo off
echo Запуск клиента SLAU...
echo.
echo Убедитесь, что Docker контейнеры запущены:
echo   docker-compose up --build
echo.
pause
dotnet run --project SLAU.Client.csproj
pause

