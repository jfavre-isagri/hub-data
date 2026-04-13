FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["HubMigration.sln", "./"]
COPY ["src/HubData.Api/HubData.Api.csproj", "src/HubData.Api/"]
COPY ["src/HubData.Application/HubData.Application.csproj", "src/HubData.Application/"]
COPY ["src/HubData.Infrastructure/HubData.Infrastructure.csproj", "src/HubData.Infrastructure/"]
COPY ["src/HubData.Client/HubData.Client.csproj", "src/HubData.Client/"]
RUN dotnet restore "src/HubData.Api/HubData.Api.csproj"

COPY . .
RUN dotnet publish "src/HubData.Api/HubData.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
EXPOSE 8080
EXPOSE 8081
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "HubData.Api.dll"]
