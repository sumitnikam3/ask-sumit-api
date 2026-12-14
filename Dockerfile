# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY src/AskSumit.Api/AskSumit.Api.csproj src/AskSumit.Api/
RUN dotnet restore src/AskSumit.Api/AskSumit.Api.csproj
COPY src/ src/
RUN dotnet publish src/AskSumit.Api/AskSumit.Api.csproj -c Release -o /app --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
ENTRYPOINT ["dotnet", "AskSumit.Api.dll"]
