# FillIn API image (development compose and production). Build with the .NET 10 SDK, run on the ASP.NET Core
# runtime (Linux, so Smart App Control on the Windows host never sees these DLLs).
#   Local:      docker compose up -d --build api          (sets ASPNETCORE_ENVIRONMENT=Development)
#   Production: docker-compose.prod.yml at the repo root  (see DEPLOY.md)

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Restore first (cached until a project file or package version changes).
COPY Directory.Build.props Directory.Packages.props ./
COPY src/FillIn.Shared/FillIn.Shared.csproj src/FillIn.Shared/
COPY src/FillIn.Api/FillIn.Api.csproj src/FillIn.Api/
COPY src/Modules/FillIn.Modules.Identity/FillIn.Modules.Identity.csproj src/Modules/FillIn.Modules.Identity/
COPY src/Modules/FillIn.Modules.Clubs/FillIn.Modules.Clubs.csproj src/Modules/FillIn.Modules.Clubs/
COPY src/Modules/FillIn.Modules.Bookings/FillIn.Modules.Bookings.csproj src/Modules/FillIn.Modules.Bookings/
COPY src/Modules/FillIn.Modules.Matches/FillIn.Modules.Matches.csproj src/Modules/FillIn.Modules.Matches/
COPY src/Modules/FillIn.Modules.Payments/FillIn.Modules.Payments.csproj src/Modules/FillIn.Modules.Payments/
COPY src/Modules/FillIn.Modules.Notifications/FillIn.Modules.Notifications.csproj src/Modules/FillIn.Modules.Notifications/
RUN dotnet restore src/FillIn.Api/FillIn.Api.csproj
COPY src/ src/
RUN dotnet publish src/FillIn.Api/FillIn.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app ./
# Folders the API writes to (Data Protection key ring, uploaded photos): mount them as volumes so they survive redeploys.
RUN mkdir -p /app/keys /app/uploads && chown -R app:app /app/keys /app/uploads
USER app
# Production unless told otherwise; HTTP inside the private network (TLS ends at the proxy). Change the port with
# ASPNETCORE_HTTP_PORTS.
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=5281 \
    DataProtection__KeysPath=/app/keys \
    Storage__LocalPath=/app/uploads \
    TZ=America/Argentina/Cordoba
EXPOSE 5281
# Liveness on /health (plain HTTP is allowed for it). The runtime image has no curl: a raw request with bash.
HEALTHCHECK --interval=15s --timeout=3s --start-period=60s --retries=5 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/${ASPNETCORE_HTTP_PORTS%%;*} && printf "GET /health HTTP/1.0\r\n\r\n" >&3 && grep -q OK <&3' || exit 1
ENTRYPOINT ["dotnet", "FillIn.Api.dll"]
