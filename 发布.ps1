param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('云影HDR', '云影剧场')]
    [string]$软件
)

$ErrorActionPreference = 'Stop'
$repoOwner = 'gh438316756'
$repoName = 'app-releases'
$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path

$apps = @{
    '云影HDR' = @{
        id = 'yunying-hdr'
        package = 'com.yunying.hdr.dpad1'
        file = '云影HDR.apk'
    }
    '云影剧场' = @{
        id = 'yunying-theater'
        package = 'com.yunying.theater'
        file = '云影剧场.apk'
    }
}

$app = $apps[$软件]
$dropDir = Join-Path $repoRoot (Join-Path '待发布' $软件)
$apkPath = Join-Path $dropDir $app.file
$notesPath = Join-Path $dropDir '更新说明.txt'
$manifestPath = Join-Path $repoRoot (Join-Path (Join-Path 'apps' $app.id) 'update.json')

if (-not (Test-Path -LiteralPath $apkPath -PathType Leaf)) {
    throw "找不到安装包：$apkPath"
}
if (-not (Test-Path -LiteralPath $notesPath -PathType Leaf)) {
    throw "请先在此文件写好中文更新内容：$notesPath"
}
$notes = (Get-Content -LiteralPath $notesPath -Raw -Encoding UTF8).Trim()
if ([string]::IsNullOrWhiteSpace($notes)) {
    throw "更新说明不能为空：$notesPath"
}

$sdkRoot = if ($env:ANDROID_SDK_ROOT) { $env:ANDROID_SDK_ROOT } else { $env:ANDROID_HOME }
if (-not $sdkRoot) {
    $sdkRoot = Join-Path $env:LOCALAPPDATA 'Android\Sdk'
}
$analyzer = Join-Path $sdkRoot 'cmdline-tools\latest\bin\apkanalyzer.bat'
$buildTools = Get-ChildItem -LiteralPath (Join-Path $sdkRoot 'build-tools') -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (-not (Test-Path -LiteralPath $analyzer -PathType Leaf) -or -not $buildTools) {
    throw '找不到 Android SDK 的 apkanalyzer 或 build-tools。'
}
$signer = Join-Path $buildTools.FullName 'apksigner.bat'
if (-not (Test-Path -LiteralPath $signer -PathType Leaf)) {
    throw "找不到 APK 签名检查工具：$signer"
}

$apkPath = (Resolve-Path -LiteralPath $apkPath).Path
$packageName = (& $analyzer manifest application-id $apkPath | Select-Object -Last 1).Trim()
$versionCode = [int]((& $analyzer manifest version-code $apkPath | Select-Object -Last 1).Trim())
$versionName = (& $analyzer manifest version-name $apkPath | Select-Object -Last 1).Trim()
if ($LASTEXITCODE -ne 0) { throw '读取 APK 版本信息失败。' }
if ($packageName -ne $app.package) {
    throw "包名不匹配。预期 $($app.package)，实际 $packageName。"
}
if ($versionCode -le 0) { throw 'APK versionCode 必须大于 0。' }
$signatureResult = & $signer verify --verbose $apkPath 2>&1
if ($LASTEXITCODE -ne 0) { throw "APK 签名校验失败：$signatureResult" }
$certificateResult = & $signer verify --print-certs $apkPath 2>&1
$certificateLine = $certificateResult | Where-Object { $_ -match 'Signer #1 certificate SHA-256 digest:' } | Select-Object -First 1
if (-not $certificateLine) { throw '读取 APK 签名证书指纹失败。' }
$signerSha256 = ([regex]::Match([string]$certificateLine, '[0-9a-fA-F]{64}$')).Value.ToLowerInvariant()

$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not $manifest.signerSha256 -or $signerSha256 -ne $manifest.signerSha256.ToLowerInvariant()) {
    throw 'APK 签名证书与已验收正式版本不一致，不能覆盖升级。'
}
if ($versionCode -le [int]$manifest.versionCode) {
    throw "APK versionCode $versionCode 没有高于仓库记录的 $($manifest.versionCode)。"
}

$credentialOutput = "protocol=https`nhost=github.com`n`n" | git -C $repoRoot credential fill 2>$null
$credential = @{}
foreach ($line in $credentialOutput) {
    if ($line -match '^([^=]+)=(.*)$') { $credential[$matches[1]] = $matches[2] }
}
if (-not $credential.password) {
    throw '未找到 GitHub 登录凭据。请先用 Git 登录此电脑上的 GitHub 账号。'
}
$headers = @{
    Authorization = "Bearer $($credential.password)"
    Accept = 'application/vnd.github+json'
    'X-GitHub-Api-Version' = '2022-11-28'
}

$sha256 = (Get-FileHash -LiteralPath $apkPath -Algorithm SHA256).Hash.ToLowerInvariant()
$sizeBytes = (Get-Item -LiteralPath $apkPath).Length
$tag = "$($app.id)-v$versionCode"
$apiRoot = "https://api.github.com/repos/$repoOwner/$repoName"
$existing = $null
try {
    $existing = Invoke-RestMethod -Headers $headers -Uri "$apiRoot/releases/tags/$tag" -Method Get
} catch {
    if (-not ($_.Exception.Response -and $_.Exception.Response.StatusCode.value__ -eq 404)) { throw }
}
if ($existing) { throw "版本 $tag 已经发布过，停止以免重复覆盖。" }

$releaseBody = @{
    tag_name = $tag
    target_commitish = 'main'
    name = "$软件 $versionName ($versionCode)"
    body = $notes
    draft = $true
    prerelease = $false
} | ConvertTo-Json
$release = Invoke-RestMethod -Headers $headers -Uri "$apiRoot/releases" -Method Post -ContentType 'application/json' -Body $releaseBody

try {
    $assetName = "$($app.id)-v$versionCode.apk"
    $uploadName = [Uri]::EscapeDataString($assetName)
    $uploadHeaders = @{
        Authorization = "Bearer $($credential.password)"
        Accept = 'application/vnd.github+json'
    }
    $uploadedAsset = Invoke-RestMethod -Headers $uploadHeaders -Uri "https://uploads.github.com/repos/$repoOwner/$repoName/releases/$($release.id)/assets?name=$uploadName" -Method Post -ContentType 'application/vnd.android.package-archive' -InFile $apkPath
    if ($uploadedAsset.name -ne $assetName) { throw "GitHub 保存的安装包名称异常：$($uploadedAsset.name)" }
    $assetUrl = "https://github.com/$repoOwner/$repoName/releases/download/$tag/$assetName"
    $manifest.enabled = $true
    $manifest.versionName = $versionName
    $manifest.versionCode = $versionCode
    $manifest.minimumVersionCode = 0
    $manifest.packageName = $packageName
    $manifest.signerSha256 = $signerSha256
    $manifest.releaseDate = (Get-Date).ToString('yyyy-MM-dd')
    $manifest.releaseNotes = $notes
    $manifest.downloadUrl = $assetUrl
    $manifest.sha256 = $sha256
    $manifest.sizeBytes = $sizeBytes
    $manifest.mandatory = $false
    $manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    $changelogPath = Join-Path (Split-Path -Parent $manifestPath) 'changelog.md'
    Set-Content -LiteralPath $changelogPath -Value "# $软件 $versionName`r`n`r`n$notes`r`n" -Encoding UTF8
    $catalogPath = Join-Path $repoRoot 'apps.json'
    $catalog = Get-Content -LiteralPath $catalogPath -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($catalogApp in $catalog.apps) {
        if ($catalogApp.appId -eq $app.id) { $catalogApp.enabled = $true }
    }
    $catalog | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $catalogPath -Encoding UTF8

    git -C $repoRoot add -- $manifestPath $changelogPath $catalogPath
    git -C $repoRoot commit -m "发布 $软件 $versionName"
    if ($LASTEXITCODE -ne 0) { throw '版本资料提交失败。' }
    git -C $repoRoot push origin main
    if ($LASTEXITCODE -ne 0) { throw '版本资料推送失败。GitHub Release 保持草稿状态。' }

    $publishBody = @{ draft = $false } | ConvertTo-Json
    $publishedRelease = Invoke-RestMethod -Headers $headers -Uri "$apiRoot/releases/$($release.id)" -Method Patch -ContentType 'application/json' -Body $publishBody
    Write-Output "已发布：$($publishedRelease.html_url)"
    Write-Output "版本：$versionName ($versionCode)"
    Write-Output "SHA-256：$sha256"
} catch {
    throw "发布未完成。GitHub 中保留了草稿版本 $tag，原因：$($_.Exception.Message)"
}
