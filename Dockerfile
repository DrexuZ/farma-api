FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copiar csproj y restaurar dependencias
COPY PharmCRM.API/PharmCRM.API.csproj PharmCRM.API/
COPY PharmCRM.Core/PharmCRM.Core.csproj PharmCRM.Core/
COPY PharmCRM.Infrastructure/PharmCRM.Infrastructure.csproj PharmCRM.Infrastructure/
COPY PharmCRM.slnx .
RUN dotnet restore PharmCRM.API/PharmCRM.API.csproj

# Copiar todo el código y compilar
COPY . .
RUN dotnet publish PharmCRM.API/PharmCRM.API.csproj -c Release -o /app/publish

# Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "PharmCRM.API.dll"]