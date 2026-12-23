# ローカルで docker compose から起動するための Dockerfile（本番向けの作り込みは M7 で行う）
# ビルドの起点（コンテキスト）は backend/ フォルダ

# ---- ビルド用ステージ ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# csproj だけ先にコピーして restore する（ソースだけ変えたときはキャッシュが効く）
COPY PerfumeReview.Api/PerfumeReview.Api.csproj PerfumeReview.Api/
RUN dotnet restore PerfumeReview.Api/PerfumeReview.Api.csproj

# 残りのソースをコピーして publish する
COPY PerfumeReview.Api/ PerfumeReview.Api/
RUN dotnet publish PerfumeReview.Api/PerfumeReview.Api.csproj -c Release -o /app/publish --no-restore

# ---- 実行用ステージ ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
USER app
ENTRYPOINT ["dotnet", "PerfumeReview.Api.dll"]
