# AgendaClinic API + Blazor WebAssembly client in one Linux image.
#   docker build -t agendaclinic .
# The WinForms client (net48) is Windows-only and is not part of the image.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, from the project files only, so the layer is reused while the code changes.
# global.json is left out on purpose: the SDK images ship the 1xx feature band.
COPY Directory.Build.props .editorconfig ./
COPY src/AgendaClinic.Domain/AgendaClinic.Domain.csproj src/AgendaClinic.Domain/
COPY src/AgendaClinic.Contracts/AgendaClinic.Contracts.csproj src/AgendaClinic.Contracts/
COPY src/AgendaClinic.Application/AgendaClinic.Application.csproj src/AgendaClinic.Application/
COPY src/AgendaClinic.Infrastructure/AgendaClinic.Infrastructure.csproj src/AgendaClinic.Infrastructure/
COPY src/AgendaClinic.Web/AgendaClinic.Web.csproj src/AgendaClinic.Web/
COPY src/AgendaClinic.Api/AgendaClinic.Api.csproj src/AgendaClinic.Api/
RUN dotnet restore src/AgendaClinic.Api/AgendaClinic.Api.csproj

COPY src/ src/
# Code analysis already gates every PR in CI; the image build skips it (its SDK band may ship other analyzer versions).
RUN dotnet publish src/AgendaClinic.Api/AgendaClinic.Api.csproj -c Release -o /app --no-restore \
    -p:UseAppHost=false -p:RunAnalyzers=false -p:EnforceCodeStyleInBuild=false -p:TreatWarningsAsErrors=false

# The full (non-chiseled, non-Alpine) runtime image ships ICU for Spanish formatting and tzdata for America/Bogota;
# the CI "container" job checks both.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Demo \
    Http__RequireHttps=false
EXPOSE 8080
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "AgendaClinic.Api.dll"]
