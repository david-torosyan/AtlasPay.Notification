FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY AtlasPay.Notification.Worker/*.csproj AtlasPay.Notification.Worker/
COPY AtlasPay.Notification.Application/*.csproj AtlasPay.Notification.Application/
COPY AtlasPay.Notification.Infrastructure/*.csproj AtlasPay.Notification.Infrastructure/
COPY AtlasPay.Notification.Domain/*.csproj AtlasPay.Notification.Domain/

RUN dotnet restore AtlasPay.Notification.Worker/AtlasPay.Notification.Worker.csproj

COPY AtlasPay.Notification.Worker/ AtlasPay.Notification.Worker/
COPY AtlasPay.Notification.Application/ AtlasPay.Notification.Application/
COPY AtlasPay.Notification.Infrastructure/ AtlasPay.Notification.Infrastructure/
COPY AtlasPay.Notification.Domain/ AtlasPay.Notification.Domain/

RUN dotnet publish AtlasPay.Notification.Worker/AtlasPay.Notification.Worker.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

USER $APP_UID

ENTRYPOINT ["dotnet", "AtlasPay.Notification.Worker.dll"]