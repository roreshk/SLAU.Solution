FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app
EXPOSE 5000
ENV ASPNETCORE_URLS=http://0.0.0.0:5000

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["SLAU.Server/SLAU.Server.csproj", "SLAU.Server/"]
COPY ["SLAU.Shared/SLAU.Shared.csproj", "SLAU.Shared/"]
RUN dotnet restore "SLAU.Server/SLAU.Server.csproj"
COPY . .
WORKDIR "/src/SLAU.Server"
RUN dotnet build "SLAU.Server.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SLAU.Server.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "SLAU.Server.dll", "5000"]

