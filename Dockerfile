FROM mcr.microsoft.com/dotnet/sdk:6.0 AS build
WORKDIR /src

COPY src/Sge.Domain/Sge.Domain.csproj src/Sge.Domain/
COPY src/Sge.Application/Sge.Application.csproj src/Sge.Application/
COPY src/Sge.Infrastructure/Sge.Infrastructure.csproj src/Sge.Infrastructure/
COPY src/Sge.Api/Sge.Api.csproj src/Sge.Api/
RUN dotnet restore src/Sge.Api/Sge.Api.csproj

COPY src/ src/
RUN dotnet publish src/Sge.Api/Sge.Api.csproj \
    --configuration Release \
    --output /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:6.0 AS runtime
WORKDIR /app
EXPOSE 8080 10000

COPY --from=build /app/publish .
ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet Sge.Api.dll"]
