FROM mcr.microsoft.com/dotnet/aspnet:10.0.16@sha256:e4f02c02f087efd118ac2d279306df7ef2c686945dd9e42e53a5666564830cd7 AS patched_runtime
FROM mcr.microsoft.com/playwright/dotnet:v1.64.1-noble@sha256:6955861f6e17b2580c00f0970198e446f006cdae6c34fb8f9ad5318aaab50da0
ARG VERSION
LABEL org.opencontainers.image.title="PrivacyPipe offline fixture browser" org.opencontainers.image.version=${VERSION} org.opencontainers.image.licenses="Apache-2.0"
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_EnableDiagnostics=0
COPY --from=patched_runtime /usr/share/dotnet/ /opt/dotnet/
ENV DOTNET_ROOT=/opt/dotnet
WORKDIR /app
COPY browser/ /app/
USER pwuser
ENTRYPOINT ["/opt/dotnet/dotnet", "/app/PrivacyPipe.BrowserWorker.dll", "--fixture-preview"]
