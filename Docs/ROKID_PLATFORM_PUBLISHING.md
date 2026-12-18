# Rokid 平台上传路径调查

## 结论

BeyondSight 是 Unity 原生 Android XR APK，目标是 **Rokid Open Platform 的 AR Studio Store**。AIUI Studio 面向 AIUI Agent 的开发、真机调试和版本审核流程，不是本项目 APK 的上传入口。

## 当前已确认

1. 开发者需要在 Rokid Open Platform 完成开发者注册和认证。
2. AR Studio Store 面向 Rokid Max / Max Pro 空间应用，项目当前使用 Station Pro + Max Pro。
3. 本项目可提交的封版包是 `0.9.4-overhead-50`，versionCode `14`，ARM64、IL2CPP、OpenXR，包名 `com.beyondsight.game`。
4. 发布前需要在平台控制台确认应用资料、支持设备、图标和截图、隐私政策、权限说明、版本说明、签名要求和审核条款。
5. 当前 APK 使用 Unity 调试签名，适合设备测试。正式商店提交前必须按平台要求配置正式发布密钥，并固定后续升级使用同一签名。

## 建议上传顺序

1. 登录 `https://open.rokid.com/`，完成开发者认证并进入 AR Studio Store 开发者控制台。
2. 创建空间应用，选择 Rokid Max Pro / AR Studio 兼容范围。
3. 填写应用名称、简介、分类、版本说明、隐私政策和权限用途，上传图标、截图和封面素材。
4. 上传正式签名 APK，核对包名、versionCode、版本名和 ABI。
5. 在平台测试渠道安装验证，检查启动、空间放置、控制器、传送裂隙和 50°视角。
6. 提交审核。审核通过后再发布到 AR Studio Store。

## 仍需在控制台确认

- 正式签名证书和 keystore 的格式、指纹及是否允许使用现有 Android App Bundle。
- AR Studio Store 当前的截图尺寸、隐私政策链接格式、年龄分级和审核时长。
- 是否需要额外的 Station Pro 兼容性声明或线下测试凭证。

官方入口：<https://open.rokid.com/>。官方平台介绍说明开发者注册认证后可使用相关开发者服务，AIUI Studio 的官方说明则把其定位为 AIUI Agent 的开发和审核工作流。
