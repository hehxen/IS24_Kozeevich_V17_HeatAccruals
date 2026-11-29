# Сборка
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/HeatAccruals.Core/HeatAccruals.Core.csproj src/HeatAccruals.Core/
COPY src/HeatAccruals.Api/HeatAccruals.Api.csproj src/HeatAccruals.Api/
RUN dotnet restore src/HeatAccruals.Api/HeatAccruals.Api.csproj
COPY src/ src/
RUN dotnet publish src/HeatAccruals.Api/HeatAccruals.Api.csproj -c Release -o /app/publish --no-restore

# Запуск
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "HeatAccruals.Api.dll"]
