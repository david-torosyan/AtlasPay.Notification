FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY AtlasPay.Notification.Api/*.csproj AtlasPay.Notification.Api/
COPY AtlasPay.Notification.Application/*.csproj AtlasPay.Notification.Application/
COPY AtlasPay.Notification.Domain/*.csproj AtlasPay.Notification.Domain/
COPY AtlasPay.Notification.Infrastructure/*.csproj AtlasPay.Notification.Infrastructure/

RUN dotnet restore AtlasPay.Notification.Api/AtlasPay.Notification.Api.csproj

COPY AtlasPay.Notification.Api/ AtlasPay.Notification.Api/
COPY AtlasPay.Notification.Application/ AtlasPay.Notification.Application/
COPY AtlasPay.Notification.Domain/ AtlasPay.Notification.Domain/
COPY AtlasPay.Notification.Infrastructure/ AtlasPay.Notification.Infrastructure/

RUN dotnet publish AtlasPay.Notification.Api/AtlasPay.Notification.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

USER $APP_UID

ENTRYPOINT ["dotnet", "AtlasPay.Notification.Api.dll"]