# AutoMouse

Windows 鼠标自动化工具：录制一系列鼠标操作并按需回放，支持手动编辑、循环、倍速和全局热键。

## 运行环境
- Windows 10/11
- .NET 10 SDK

## 构建 & 运行
```bash
dotnet build AutoMouse.sln
dotnet run --project AutoMouse
```

## 测试
```bash
dotnet test AutoMouse.Tests
```

## 使用
1. **F9** 开始/停止录制（移动、左/右/中键点击、双击、拖拽、滚轮都会被捕获，时间间隔保留）。
2. 在步骤表格里编辑坐标/延迟，或上移/下移/删除/插入等待。
3. 设置循环次数与倍速，**F10** 播放。
4. **F12** 随时紧急停止（播放/录制都停）。
5. 保存/加载 `.json` 脚本。

## 热键默认
| 键 | 功能 |
|---|---|
| F9 | 录制 开/关 |
| F10 | 播放 |
| F12 | 紧急停止 |

## 架构
见 `docs/superpowers/specs/2026-07-23-automouse-design.md`。
