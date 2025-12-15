FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app
EXPOSE 6000
ENV ASPNETCORE_URLS=http://0.0.0.0:6000

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["SLAU.Worker/SLAU.Worker.csproj", "SLAU.Worker/"]
COPY ["SLAU.Shared/SLAU.Shared.csproj", "SLAU.Shared/"]
RUN dotnet restore "SLAU.Worker/SLAU.Worker.csproj"
COPY . .
WORKDIR "/src/SLAU.Worker"
RUN dotnet build "SLAU.Worker.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SLAU.Worker.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
CMD ["dotnet", "SLAU.Worker.dll", "6000"]

