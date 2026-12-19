FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Shared/ Shared/
COPY NotificationService/ NotificationService/
RUN dotnet publish NotificationService -c Release -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish .
ENTRYPOINT ["dotnet", "NotificationService.dll"]
