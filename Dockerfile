FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY SpeakUp.csproj ./
RUN dotnet restore SpeakUp.csproj
COPY . ./
RUN dotnet publish SpeakUp.csproj -c Release --no-restore -p:UseAppHost=false -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish ./
ENV ASPNETCORE_HTTP_PORTS=8080
ENV DataProtection__KeyDirectory=/home/app/.aspnet/DataProtection-Keys
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys && chown -R app:app /home/app
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "SpeakUp.dll"]
