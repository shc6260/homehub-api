FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/HomeHub.Api/HomeHub.Api.csproj src/HomeHub.Api/
RUN dotnet restore src/HomeHub.Api/HomeHub.Api.csproj

COPY . .
RUN dotnet publish src/HomeHub.Api/HomeHub.Api.csproj \
    -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID

ENTRYPOINT ["dotnet", "HomeHub.Api.dll"]
