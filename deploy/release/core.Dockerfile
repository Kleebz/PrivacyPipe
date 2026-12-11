FROM mcr.microsoft.com/dotnet/aspnet:10.0.16@sha256:e4f02c02f087efd118ac2d279306df7ef2c686945dd9e42e53a5666564830cd7
ARG VERSION
LABEL org.opencontainers.image.title="PrivacyPipe fixture core" org.opencontainers.image.version=${VERSION} org.opencontainers.image.licenses="Apache-2.0"
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 PRIVACYPIPE_DRY_RUN=true DOTNET_EnableDiagnostics=0
WORKDIR /app
COPY api/ /app/api/
COPY worker/ /app/worker/
COPY cli/ /app/cli/
COPY mcp/ /app/mcp/
COPY recovery/ /app/recovery/
USER 1654
ENTRYPOINT ["dotnet", "/app/api/PrivacyPipe.Api.dll"]
