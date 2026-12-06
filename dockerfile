# Build
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY src/*.csproj ./

RUN dotnet restore

COPY src/ ./

RUN dotnet publish --no-restore -c Release -o /app

# Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime

WORKDIR /app

RUN apk add --no-cache tzdata \
    && addgroup -S appgroup -g 431 \
    && adduser -S -u 431 -G appgroup appuser

COPY --from=build --chown=appuser:appgroup /app ./

USER appuser

ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=true

ENV PORT=8080
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --retries=3 \
    CMD wget -q --spider --no-check-certificate https://localhost:${PORT}/meta.json || exit 1

ENTRYPOINT ["dotnet", "FileSyncService.dll"]
