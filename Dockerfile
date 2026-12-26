FROM node:24-alpine AS editor
WORKDIR /app/src/Bijou.Trades.Client
COPY src/Bijou.Trades.Client/package*.json ./
RUN npm ci --ignore-scripts
COPY src/Bijou.Trades.Client ./
RUN npx nuxt prepare && npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app
COPY global.json Directory.Build.props ./
COPY src/Bijou.Trades.Core src/Bijou.Trades.Core
COPY src/Bijou.Trades.Server src/Bijou.Trades.Server
COPY starter starter
COPY --from=editor /app/src/Bijou.Trades.Server/wwwroot/_cms src/Bijou.Trades.Server/wwwroot/_cms
RUN dotnet publish src/Bijou.Trades.Server -c Release -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish .
# Mount a volume here. It holds the site, the accounts and the generated output.
ENV Cms__Root=/data
RUN mkdir /data && chown app /data
VOLUME /data
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Bijou.Trades.Server.dll"]
