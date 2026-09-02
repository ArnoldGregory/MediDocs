# ── build ────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY . .
RUN dotnet restore "MediDocs.API.csproj"
RUN dotnet publish "MediDocs.API.csproj" -c Release -o /app/publish --no-restore

# ── runtime ──────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish ./

# Uploads (documents) are persisted on a named volume; keep the dir present.
VOLUME ["/app/wwwroot/uploads"]

EXPOSE 5000
ENV ASPNETCORE_URLS=http://+:5000
ENTRYPOINT ["dotnet", "MediDocs.API.dll"]