#!/bin/sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)

DOTNET_BIN=${DOTNET_BIN:-dotnet}
if ! command -v "$DOTNET_BIN" >/dev/null 2>&1; then
    printf 'Cannot find %s. Put the .NET 6 SDK on PATH or set DOTNET_BIN to its dotnet executable.\n' "$DOTNET_BIN" >&2
    exit 1
fi

ITERATIONS=${ITERATIONS:-100000}
WARMUP=${WARMUP:-1000}
OUTPUT_DIR=${OUTPUT_DIR:-"$SCRIPT_DIR/results"}

case $OUTPUT_DIR in
    /*) ;;
    *) OUTPUT_DIR=$PWD/$OUTPUT_DIR ;;
esac
case $ITERATIONS in
    ''|*[!0-9]*|0)
        echo "ITERATIONS must be a positive decimal integer" >&2
        exit 2
        ;;
esac
case $WARMUP in
    ''|*[!0-9]*)
        echo "WARMUP must be a non-negative decimal integer" >&2
        exit 2
        ;;
esac

BUILD_DIR=$SCRIPT_DIR/build
mkdir -p "$BUILD_DIR" "$OUTPUT_DIR"
OUTPUT_DIR=$(CDPATH= cd -- "$OUTPUT_DIR" && pwd)

DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 \
    "$DOTNET_BIN" build "$SCRIPT_DIR/UProveBench.csproj" \
    --configuration Release --nologo --output "$BUILD_DIR"

DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 \
    ITERATIONS="$ITERATIONS" WARMUP="$WARMUP" OUTPUT_DIR="$OUTPUT_DIR" \
    "$DOTNET_BIN" "$BUILD_DIR/UProveBench.dll"
