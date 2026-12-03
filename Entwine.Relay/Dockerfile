# The mailbox for Entwine's own pairing, as a small container. See docs/RELAY.md.
#   docker build -t entwine-relay Entwine.Relay
# The .NET images below follow the 10.0 tag; build with --pull now and then to pick up their security fixes.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Entwine.Relay.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .

# The setup boxes are written here now and then, so a restart does not empty them.
RUN mkdir /data && chown $APP_UID /data
VOLUME /data
ENV ENTWINE_DATA=/data/boxes.bin

# It listens on 8080, which the base image already sets (ASPNETCORE_HTTP_PORTS).
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Entwine.Relay.dll"]
