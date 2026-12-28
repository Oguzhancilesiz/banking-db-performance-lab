# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Statement.Api/Statement.Api.csproj src/Statement.Api/packages.lock.json src/Statement.Api/
COPY src/DbLab.Bench/DbLab.Bench.csproj src/DbLab.Bench/packages.lock.json src/DbLab.Bench/
RUN dotnet restore src/Statement.Api --locked-mode && dotnet restore src/DbLab.Bench --locked-mode
COPY sql/ sql/
COPY src/ src/
RUN dotnet publish src/Statement.Api --no-restore -c Release -o /out/api \
 && dotnet publish src/DbLab.Bench --no-restore -c Release -o /out/lab

# Chiseled images have no shell, no package manager and run as a non-root user.
FROM mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled-extra AS lab
WORKDIR /app
COPY --from=build /out/lab .
ENTRYPOINT ["dotnet", "dblab.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS api
WORKDIR /app
COPY --from=build /out/api .
EXPOSE 8080
ENTRYPOINT ["dotnet", "Statement.Api.dll"]
