FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
ARG TARGETARCH
WORKDIR /src

COPY src/DungeonEscape.Api/DungeonEscape.Api.csproj src/DungeonEscape.Api/
COPY src/DungeonEscape.Core/DungeonEscape.Core.csproj src/DungeonEscape.Core/
RUN dotnet restore src/DungeonEscape.Api/DungeonEscape.Api.csproj --arch "$TARGETARCH" \
    -p:NuGetAuditMode=all -warnaserror

COPY src/DungeonEscape.Api/ src/DungeonEscape.Api/
COPY src/DungeonEscape.Core/ src/DungeonEscape.Core/
RUN dotnet publish src/DungeonEscape.Api/DungeonEscape.Api.csproj -c Release --arch "$TARGETARCH" \
    --no-restore --self-contained false -p:UseAppHost=false -p:DebugType=None \
    -p:IsTransformWebConfigDisabled=true -warnaserror -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && install -d -m 0700 -o app -g app /data

WORKDIR /app
COPY --from=build /publish/ ./
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__DungeonEscape="Data Source=/data/dungeon-escape.sqlite;Default Timeout=5"
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "DungeonEscape.Api.dll"]
