# Run from PowerShell 7 with Visual Studio x64 C++ tools, Git, tar and CMake.
param([Parameter(Mandatory)][string]$Work, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$w = (New-Item -ItemType Directory -Path $Work).FullName
$destination = (New-Item -ItemType Directory -Path $Out).FullName
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
try {
    $env:TEMP = $env:TMP = $w
    git init -q "$w/common"
    git -C "$w/common" fetch --depth 1 https://github.com/moonlight-stream/moonlight-common-c.git ab8181cabaea5deb69d4c7d3911a04ecdfa4e114
    git -C "$w/common" checkout -q FETCH_HEAD
    git -C "$w/common" submodule update --init --recursive --depth 1
    git init -q "$w/xml"
    git -C "$w/xml" fetch --depth 1 https://github.com/libexpat/libexpat.git 4575e52f83e0d6d7bd24939eab8952bbc7bc358f
    git -C "$w/xml" checkout -q FETCH_HEAD
    Invoke-WebRequest https://conda.anaconda.org/conda-forge/win-64/openssl-3.5.10-hcddeb53_0.conda -OutFile "$w/openssl.zip"
    if ((Get-FileHash "$w/openssl.zip").Hash -ne '9573f874b2873e225e42fff83afa3c37dadab6d4cdf7b511385dbcaef3248d61') {
        throw 'Unexpected OpenSSL archive hash'
    }
    tar -xf "$w/openssl.zip" -C $w
    tar -xf (Get-ChildItem "$w/pkg-*.zst").FullName -C $w
    cmake -S "$w/xml/expat" -B "$w/e" -A x64 -DEXPAT_SHARED_LIBS=OFF -DEXPAT_BUILD_TESTS=OFF -DEXPAT_BUILD_TOOLS=OFF -DEXPAT_BUILD_EXAMPLES=OFF "-DCMAKE_INSTALL_PREFIX=$w/Library"
    cmake --build "$w/e" --config Release --target install
    cmake -S "$w/common" -B "$w/b" -A x64 "-DCMAKE_PREFIX_PATH=$w/Library" "-DOPENSSL_ROOT_DIR=$w/Library" -DCMAKE_WINDOWS_EXPORT_ALL_SYMBOLS=ON "-DCMAKE_POLICY_VERSION_MINIMUM=3.5" -DCMAKE_C_FLAGS=-DXML_STATIC
    cmake --build "$w/b" --config Release --parallel 6
    Copy-Item "$w/b/Release/moonlight-common-c.dll","$w/Library/bin/libcrypto-3-x64.dll","$w/common/LICENSE.txt" -Destination $destination
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
}
