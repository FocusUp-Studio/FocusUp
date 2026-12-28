FROM mcr.microsoft.com/dotnet/sdk:10.0 AS base

WORKDIR /app

COPY FocusUp.csproj Directory.Build.props ./
RUN dotnet restore

COPY Program.cs GlobalUsings.cs ./
COPY Application/ ./Application/
COPY Common/ ./Common/
COPY Controllers/ ./Controllers/
COPY Domain/ ./Domain/
COPY Infrastructure/ ./Infrastructure/
COPY Properties/launchSettings.json ./Properties/
COPY wwwroot/uploads/badges/*.svg ./wwwroot/uploads/badges/

# development build
FROM base AS development

EXPOSE 8080

CMD ["dotnet", "watch", "run", "--project", "FocusUp.csproj", "--urls=http://0.0.0.0:8080"]

# production build
FROM base AS build

RUN dotnet publish FocusUp.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false


# production server
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS production

WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080

EXPOSE 8080

RUN mkdir -p /app/Data && chown -R app:app /app/Data
# Source identity is baked into an immutable runtime file, never read from Railway variables.
ARG FOCUSUP_SOURCE_REVISION=development
ARG FOCUSUP_RELEASE_VERSION=development
RUN case "$FOCUSUP_SOURCE_REVISION" in development) ;; *[!0-9a-f]*|'') exit 1 ;; *) test "${#FOCUSUP_SOURCE_REVISION}" -eq 40 ;; esac \
    && case "$FOCUSUP_RELEASE_VERSION" in ''|*[!A-Za-z0-9.+-]*) exit 1 ;; *) test "${#FOCUSUP_RELEASE_VERSION}" -le 80 ;; esac \
    && printf '{"revision":"%s","version":"%s"}\n' "$FOCUSUP_SOURCE_REVISION" "$FOCUSUP_RELEASE_VERSION" > /app/release.json
USER app

ENTRYPOINT ["dotnet", "FocusUp.dll"]