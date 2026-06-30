FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY PrinzipPriceWatcher.sln ./
COPY src/PrinzipPriceWatcher.Api/PrinzipPriceWatcher.Api.csproj src/PrinzipPriceWatcher.Api/

RUN dotnet restore src/PrinzipPriceWatcher.Api/PrinzipPriceWatcher.Api.csproj

COPY src/PrinzipPriceWatcher.Api/ src/PrinzipPriceWatcher.Api/

RUN dotnet publish src/PrinzipPriceWatcher.Api/PrinzipPriceWatcher.Api.csproj \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

RUN mkdir -p /app/data/emails

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production

EXPOSE 8080

VOLUME ["/app/data"]

ENTRYPOINT ["dotnet", "PrinzipPriceWatcher.Api.dll"]
