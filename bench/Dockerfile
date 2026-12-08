FROM mcr.microsoft.com/dotnet/sdk:6.0.428-1-bookworm-slim@sha256:43b7b0469f4565201bc18bae6a8bb49a0336181c7dee7d7747b86ffe0fa63986 AS build

WORKDIR /workspace
COPY . .
RUN dotnet publish bench/UProveBench.csproj --configuration Release --output /out

FROM mcr.microsoft.com/dotnet/runtime:6.0.36-bookworm-slim@sha256:6c08e080a59937534210cadc5f6d465f32af2aa4cd2af3d1f606dfc12dca70e4

WORKDIR /app
COPY --from=build /out/ ./
ENTRYPOINT ["dotnet", "UProveBench.dll"]
