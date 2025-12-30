FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY ["InventorySystem/UserManagementService/UserManagementService.csproj", "UserManagementService/"]
COPY ["InventorySystem/EntityContracts/EntityContracts.csproj", "EntityContracts/"]
COPY ["TransformationService/src/TransformationEngine.Integration/TransformationEngine.Integration.csproj", "TransformationEngine.Integration/"]
RUN dotnet restore "UserManagementService/UserManagementService.csproj"
COPY InventorySystem/UserManagementService/ UserManagementService/
COPY InventorySystem/EntityContracts/ EntityContracts/
COPY TransformationService/src/TransformationEngine.Integration/ TransformationEngine.Integration/
WORKDIR "/src/UserManagementService"
RUN dotnet build "UserManagementService.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "UserManagementService.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "UserManagementService.dll"]

