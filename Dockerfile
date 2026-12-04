# APSFlow.Web 컨테이너 이미지 (amd64 / arm64 모두 빌드 가능)

# 1) 빌드 단계 : SDK로 게시(publish)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# 프로젝트 파일만 먼저 복사해서 패키지 복원 → 소스만 바뀌면 이 층은 캐시 재사용
COPY src/APSFlow.Engine/APSFlow.Engine.csproj src/APSFlow.Engine/
COPY src/APSFlow.Data/APSFlow.Data.csproj src/APSFlow.Data/
COPY src/APSFlow.Web/APSFlow.Web.csproj src/APSFlow.Web/
RUN dotnet restore src/APSFlow.Web/APSFlow.Web.csproj

COPY src/APSFlow.Engine/ src/APSFlow.Engine/
COPY src/APSFlow.Data/ src/APSFlow.Data/
COPY src/APSFlow.Web/ src/APSFlow.Web/
RUN dotnet publish src/APSFlow.Web/APSFlow.Web.csproj -c Release -o /app --no-restore

# 2) 실행 단계 : 런타임만 있는 작은 이미지
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_HTTP_PORTS=8080 \
    TZ=Asia/Seoul
EXPOSE 8080

# 기본 이미지의 비관리자 사용자로 실행
USER $APP_UID
ENTRYPOINT ["dotnet", "APSFlow.Web.dll"]
