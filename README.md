# 云影软件发布中心

此仓库集中维护多个软件的公开版本索引和更新说明。线路配置继续留在原线路仓库。

## 目录

- `apps.json`：软件目录和各软件版本信息入口。
- `apps/<应用ID>/update.json`：应用更新器读取的版本元数据。
- `apps/<应用ID>/changelog.md`：用户可读的版本说明。
- APK、EXE 等安装包发布到本仓库的 GitHub Releases，不直接提交到 Git 历史。

当前元数据均为未发布模板。完成正式签名、安装包校验和设备验收后，再填写版本号、下载地址及 SHA-256，并启用对应条目。

## 发布约定

1. 应用 ID、Android applicationId 和正式签名密钥保持稳定。
2. Android 每次更新递增 `versionCode`，更新包使用相同包名和正式签名。
3. 上传 GitHub Release 附件后，计算 APK 的 SHA-256，再更新对应 `update.json`。
4. 检查更新的客户端先读取 `apps.json`，再读取应用自己的 `update.json`。
5. 客户端安装前核对 SHA-256。版本元数据后续应加入数字签名验证。
6. 不提交签名密钥、密钥库、密码、用户数据、线路私密信息或本地构建产物。

## 元数据字段

`update.json` 使用 UTF-8 JSON。未发布条目保持 `enabled` 为 `false`。

```json
{
  "schemaVersion": 1,
  "appId": "example-app",
  "enabled": false,
  "versionName": "",
  "versionCode": 0,
  "minimumVersionCode": 0,
  "packageName": "",
  "releaseDate": "",
  "releaseNotes": "changelog.md",
  "downloadUrl": "",
  "sha256": "",
  "sizeBytes": 0,
  "mandatory": false
}
```

`versionCode` 应为正整数。公开发布时 `downloadUrl` 指向对应 GitHub Release 附件，`sha256` 使用 64 位十六进制摘要。
