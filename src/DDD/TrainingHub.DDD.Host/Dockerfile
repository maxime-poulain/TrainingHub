FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Copy solution and project files for layer-cached restore.
#
# The three root files come first and none of them is optional. Central package management lives in
# Directory.Packages.props, so without it every PackageReference below has no version and restore
# fails; Directory.Build.props carries Nullable and ImplicitUsings, which would silently switch off
# rather than fail; .editorconfig carries every analyzer severity this repository chose, and without
# it the build stage compiles the same source under the analyzers' own defaults — which stays green
# for as long as those choices only tighten a rule, and goes red the first time one of them
# deliberately loosens one. `COPY src/ src/` further down reaches none of the three — they sit at
# the root.
COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY TrainingHub.slnx .
COPY src/Shared/TrainingHub.Shared/TrainingHub.Shared.csproj src/Shared/TrainingHub.Shared/
COPY src/Shared/TrainingHub.Shared.Application/TrainingHub.Shared.Application.csproj src/Shared/TrainingHub.Shared.Application/
COPY src/Shared/TrainingHub.Shared.Infrastructure/TrainingHub.Shared.Infrastructure.csproj src/Shared/TrainingHub.Shared.Infrastructure/
COPY src/Shared/TrainingHub.Shared.Api/TrainingHub.Shared.Api.csproj src/Shared/TrainingHub.Shared.Api/
COPY src/Shared/Catalog/TrainingHub.Shared.Catalog.Domain/TrainingHub.Shared.Catalog.Domain.csproj src/Shared/Catalog/TrainingHub.Shared.Catalog.Domain/
COPY src/Shared/Catalog/TrainingHub.Shared.Catalog.Application/TrainingHub.Shared.Catalog.Application.csproj src/Shared/Catalog/TrainingHub.Shared.Catalog.Application/
COPY src/Shared/Catalog/TrainingHub.Shared.Catalog.Infrastructure/TrainingHub.Shared.Catalog.Infrastructure.csproj src/Shared/Catalog/TrainingHub.Shared.Catalog.Infrastructure/
COPY src/Shared/Catalog/TrainingHub.Shared.Catalog.Api/TrainingHub.Shared.Catalog.Api.csproj src/Shared/Catalog/TrainingHub.Shared.Catalog.Api/
COPY src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Domain/TrainingHub.Shared.Scheduling.Domain.csproj src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Domain/
COPY src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Application/TrainingHub.Shared.Scheduling.Application.csproj src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Application/
COPY src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure/TrainingHub.Shared.Scheduling.Infrastructure.csproj src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure/
COPY src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Api/TrainingHub.Shared.Scheduling.Api.csproj src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Api/
COPY src/TrainingHub.Translations/TrainingHub.Translations.csproj src/TrainingHub.Translations/
COPY src/DDD/Catalog/TrainingHub.DDD.Catalog.Domain/TrainingHub.DDD.Catalog.Domain.csproj src/DDD/Catalog/TrainingHub.DDD.Catalog.Domain/
COPY src/DDD/Catalog/TrainingHub.DDD.Catalog.Application/TrainingHub.DDD.Catalog.Application.csproj src/DDD/Catalog/TrainingHub.DDD.Catalog.Application/
COPY src/DDD/Catalog/TrainingHub.DDD.Catalog.Infrastructure/TrainingHub.DDD.Catalog.Infrastructure.csproj src/DDD/Catalog/TrainingHub.DDD.Catalog.Infrastructure/
COPY src/DDD/Catalog/TrainingHub.DDD.Catalog.Api/TrainingHub.DDD.Catalog.Api.csproj src/DDD/Catalog/TrainingHub.DDD.Catalog.Api/
COPY src/DDD/Scheduling/TrainingHub.DDD.Scheduling.Domain/TrainingHub.DDD.Scheduling.Domain.csproj src/DDD/Scheduling/TrainingHub.DDD.Scheduling.Domain/
COPY src/DDD/Scheduling/TrainingHub.DDD.Scheduling.Application/TrainingHub.DDD.Scheduling.Application.csproj src/DDD/Scheduling/TrainingHub.DDD.Scheduling.Application/
COPY src/DDD/Scheduling/TrainingHub.DDD.Scheduling.Infrastructure/TrainingHub.DDD.Scheduling.Infrastructure.csproj src/DDD/Scheduling/TrainingHub.DDD.Scheduling.Infrastructure/
COPY src/DDD/Scheduling/TrainingHub.DDD.Scheduling.Api/TrainingHub.DDD.Scheduling.Api.csproj src/DDD/Scheduling/TrainingHub.DDD.Scheduling.Api/
COPY src/DDD/TrainingHub.DDD.Host/TrainingHub.DDD.Host.csproj src/DDD/TrainingHub.DDD.Host/

RUN dotnet restore src/DDD/TrainingHub.DDD.Host/TrainingHub.DDD.Host.csproj

# Copy source code and publish
COPY src/ src/
RUN dotnet publish src/DDD/TrainingHub.DDD.Host/TrainingHub.DDD.Host.csproj -c Release -o /app/publish --no-restore

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080

# For the compose healthcheck alone: the aspnet image ships neither curl nor wget, and a check
# that guesses at tooling is how the SeaweedFS one went wrong once. Installed as root, before the
# user drops. See ADR 0037.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

# The file sink writes under /app/logs, and /app belongs to root while the process does not run
# as root. The directory has to exist and be writable before the user drops, because Serilog
# reports a sink it cannot open through SelfLog — which nobody reads — and then logs to the
# console alone, looking healthy.
RUN mkdir logs && chown $APP_UID logs

# The aspnet images ship a non-root account for exactly this; running as root is the default only
# because changing it would break images that write where they should not.
USER $APP_UID

ENTRYPOINT ["dotnet", "TrainingHub.DDD.Host.dll"]
