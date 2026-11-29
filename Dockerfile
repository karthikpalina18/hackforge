FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY HackForge.csproj ./
RUN dotnet restore HackForge.csproj
COPY . ./
RUN dotnet publish HackForge.csproj -c Release --no-restore -o /publish -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish ./
ENV ASPNETCORE_ENVIRONMENT=Production
USER app
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://0.0.0.0:${PORT:-8080} exec dotnet HackForge.dll"]
