#!/usr/bin/env bash
# Builds the Linux Native AOT zips (build.cs --target=Aot) in a manylinux_2_34 container:
#     build/aot-linux.sh x64|arm64        (from the repository root, on a machine of that architecture)
#
# A Native AOT binary needs at least the glibc of the machine that linked it. Linked directly on the newest Ubuntu
# it cannot be loaded on Debian 12/13, Ubuntu 22.04/24.04 or RHEL 9, so it is linked against glibc 2.34, and the
# smoke tests run there as well. 2.34 and not older because that is what the prebuilt libe_sqlite3.so from NuGet
# (SQLitePCLRaw 2.1.13) needs. The last step fails if anything that ships needs a newer one.
set -euo pipefail

arch="${1:?usage: build/aot-linux.sh x64|arm64}"
case "$arch" in
    x64)   image=quay.io/pypa/manylinux_2_34_x86_64 ;;
    arm64) image=quay.io/pypa/manylinux_2_34_aarch64 ;;
    *) echo "architecture must be x64 or arm64, got '$arch'" >&2; exit 2 ;;
esac

# Mounted at its own path, so paths in build output mean the same outside. GITHUB_* carry the tag for the Version
# target; GITHUB_OUTPUT is a file outside the repository, so it is mounted too.
docker_args=(--rm -v "$PWD:$PWD" -w "$PWD"
    -e ARCH="$arch" -e OWNER="$(id -u):$(id -g)"
    -e GITHUB_REF_TYPE -e GITHUB_REF_NAME -e GITHUB_REF)
if [[ -n "${GITHUB_OUTPUT:-}" ]]; then
    docker_args+=(-e GITHUB_OUTPUT -v "$GITHUB_OUTPUT:$GITHUB_OUTPUT")
fi

docker run -i "${docker_args[@]}" "$image" bash -s <<'CONTAINER'
set -euo pipefail
# The build runs as root; hand the files back to the caller, whether or not it worked.
trap 'chown -R "$OWNER" .' EXIT

dnf -y -q install clang zlib-devel openssl-devel krb5-libs libicu fontconfig harfbuzz sqlite-libs python3 > /dev/null
curl -fsSL --retry 5 https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
for channel in 10.0 11.0; do
    bash /tmp/dotnet-install.sh --channel "$channel" --install-dir /opt/dotnet > /dev/null
done
export PATH="/opt/dotnet:$PATH" DOTNET_ROOT=/opt/dotnet DOTNET_NOLOGO=true DOTNET_CLI_TELEMETRY_OPTOUT=true
(cd / && git config --global --add safe.directory '*')

dotnet build/build.cs -- --target=Aot --arch="$ARCH" < /dev/null

newest=$(find RdlCmd RdlNative PdfNative -path "*/linux-$ARCH-aot/publish/*" -type f \( -name '*.so' -o -name RdlCmd \) \
    -exec objdump -T {} + | grep -o 'GLIBC_[0-9.]*' | sort -Vu | tail -1)
echo "Newest glibc symbol needed: $newest"
if [[ -z "$newest" || "$(printf '%s\nGLIBC_2.34\n' "$newest" | sort -V | tail -1)" != GLIBC_2.34 ]]; then
    echo "The Linux AOT binaries must not need more than glibc 2.34." >&2
    exit 1
fi

# Without this flag a host that closes the library (PHP, at the end of every script) crashes.
for name in Rdl Pdf; do
    library="${name}Native/bin/Release/net10.0/linux-$ARCH-aot/publish/${name,,}native.so"
    if ! readelf -d "$library" | grep NODELETE > /dev/null; then
        echo "$library must be linked with -z nodelete." >&2
        exit 1
    fi
done
CONTAINER
