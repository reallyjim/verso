# syntax=docker/dockerfile:1

# 1. Build the React SPA
FROM node:22-alpine AS client
WORKDIR /client
COPY client/package.json client/package-lock.json ./
RUN npm ci
COPY client/ ./
RUN npm run build

# 2. Publish the API
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY Directory.Build.props Verso.sln ./
COPY src/Verso.Domain/Verso.Domain.csproj src/Verso.Domain/
COPY src/Verso.Application/Verso.Application.csproj src/Verso.Application/
COPY src/Verso.Infrastructure/Verso.Infrastructure.csproj src/Verso.Infrastructure/
COPY src/Verso.Api/Verso.Api.csproj src/Verso.Api/
RUN dotnet restore src/Verso.Api/Verso.Api.csproj
COPY src/ src/
RUN dotnet publish src/Verso.Api/Verso.Api.csproj -c Release -o /out --no-restore -p:OpenApiGenerateDocuments=false

# 3. Runtime: published API plus the SPA build in wwwroot, running as a non-root user
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && apt-get clean \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=api /out ./
COPY --from=client /client/dist ./wwwroot
RUN mkdir -p /data/covers && chown -R $APP_UID /data
USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Verso.Api.dll"]
