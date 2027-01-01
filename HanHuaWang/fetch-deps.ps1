# 可选脚本：仓库里已自带 <25 MB 的 .001/.002 分包，一般不需要运行本脚本。
# 仅当你想要完整 zip（例如核对官方原包、或替换成新版组件）时使用。
param(
    [switch]$Force,
    [string]$FromLocal = ""
)
$ErrorActionPreference = "Stop"
$assets = Join-Path $PSScriptRoot "assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null

$deps = @(
    @{
        File = "BepInEx6_IL2CPP.zip"
        Url  = "https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip"
        Sha  = "0DB23E255F957D8C8E1EB5FA4C3A02487B14B9440EB2864ABF30E9EC76CA1F60"
    },
    @{
        File = "BepInEx6_IL2CPP_x86.zip"
        Url  = "https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x86-6.0.0-be.794%2B54792c7.zip"
        Sha  = "926A28EE84976C8C26A45A3DBC706F5AE8ABDD019DD0ED6BD3F1BEAFC1E6BFDC"
    }
)

foreach ($d in $deps) {
    $dest = Join-Path $assets $d.File
    if ((-not $Force) -and (Test-Path $dest)) {
        $h = (Get-FileHash $dest -Algorithm SHA256).Hash
        if ($h -eq $d.Sha) {
            Write-Host "[OK] $($d.File) 已存在且校验通过"
            continue
        }
    }

    $tmp = "$dest.download"
    Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    if ($FromLocal -and (Test-Path (Join-Path $FromLocal $d.File))) {
        Write-Host "[COPY] $($d.File)"
        Copy-Item (Join-Path $FromLocal $d.File) $tmp -Force
    }
    else {
        Write-Host "[GET ] $($d.File)（约 $([math]::Round(($(if ($d.File -like '*x86*') { 36 } else { 39 })), 0)) MB，官方构建下载可能较慢）..."
        & curl.exe -fL --retry 3 --retry-all-errors -o $tmp $d.Url
        if ($LASTEXITCODE -ne 0) {
            throw "下载失败：$($d.File)。请检查网络，或手动下载后保存为 $dest"
        }
    }

    $actual = (Get-FileHash $tmp -Algorithm SHA256).Hash
    if ($actual -ne $d.Sha) {
        Remove-Item $tmp -Force -ErrorAction SilentlyContinue
        throw "SHA256 校验失败：$($d.File)（期望 $($d.Sha)，实际 $actual）。若官方构建已更新，请调整脚本中的 Url 与 Sha。"
    }
    Move-Item $tmp $dest -Force
    Write-Host "[DONE] $($d.File)"
}

Write-Host ""
Write-Host "依赖已就绪，现在可以执行 dotnet publish 构建。"
