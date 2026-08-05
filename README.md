# AgentVsix

在 VS2022、2026 里用**自定义 OpenAI 兼容 API**（自己指定 Base URL / API Key / Model）驱动的 Agent 插件。
是一个独立的工具窗口，具备读文件、写文件、局部替换、搜索代码、编译解决方案、查看当前打开文档等"工具调用"能力。

![主界面](images/主界面.png)

## 一、编译前准备

1. 安装 **Visual Studio 2022**（17.8 及以上），并在"Visual Studio Installer"里勾选工作负载：
   - **Visual Studio 扩展开发 (Visual Studio extension development)**
2. 用 VS2022 打开 `AgentVsix.sln`，首次打开会自动还原 NuGet 包（`Microsoft.VisualStudio.SDK`、
   `Microsoft.VSSDK.BuildTools`、`Newtonsoft.Json`）。如果没有自动还原，右键解决方案 →
   "还原 NuGet 包"。
3. 直接按 F5（或 Ctrl+F5）启动调试：会打开一个"实验实例"(Experimental Instance) 的 VS2022，
   插件已自动加载在里面，不影响你日常使用的正式 VS。
4. 想正式安装：在 `bin\Debug` 或 `bin\Release` 目录下找到生成的 `AgentVsix.vsix`，双击安装到
   正式的 VS2022 即可。

> 说明：这是标准的 VSIX 扩展工程，用到的都是微软官方 NuGet 包，没有任何"破解/劫持"成分。

## 二、使用方法

1. 打开菜单 **视图(View) → Agent Copilot 窗口**（或者顶部菜单里能看到入口），会弹出一个可停靠的工具窗口。
![设置](images/设置.png)
2. 展开「模型提供商」，点「新增」填写：
   - **名称**：自己起的标识，例如 "DeepSeek"、"公司内网模型"
   - **Base URL**：OpenAI 兼容接口根地址，例如：
     - 官方 OpenAI: `https://api.openai.com/v1`
     - DeepSeek: `https://api.deepseek.com/v1`
     - 智谱 GLM: `https://open.bigmodel.cn/api/paas/v4`
     - 自建/中转服务：填你自己的地址，只要实现了 `/chat/completions` 接口且返回格式兼容即可
   - **API Key**：对应服务商的密钥
   - **Model**：模型 ID，例如 `gpt-4o`、`deepseek-chat`、`glm-4.6` 等

   可以新增多个提供商，用同一行的下拉框随时切换；「编辑」「删除」也在这一行。
![添加](images/添加.png)
3. 顶部的会话下拉框可以「新建会话」开一个全新的、互不干扰的上下文，或者「删除」当前会话。
   会话标题会在你发第一条消息后自动改成消息摘要，方便在下拉框里区分。
4. 在底部输入框描述任务，例如："帮我看看 Foo.cs 里有没有空引用问题，如果有就改掉，改完编译一下"，
   Ctrl+Enter 或点"发送"。
5. 你会在对话记录里实时看到 Agent 依次调用了哪些工具（`调用工具: read_file(...)`）、
   工具返回了什么、以及最终的文字回复（打字机效果流式显示）。改文件前会弹 diff 确认框。



## 三、已内置的工具

| 工具 | 作用 |
|---|---|
| `read_file` | 读取解决方案内某个文件的完整内容 |
| `write_file` | 新建或整体覆盖写入某个文件 |
| `search_replace_in_file` | 精确的局部字符串替换（要求 old_str 唯一匹配），比整文件重写更安全 |
| `list_files` | 列出目录下的文件（支持通配符，自动跳过 bin/obj/.git 等） |
| `search_in_files` | 按关键字在全部文本文件里搜索，返回文件名+行号 |
| `build_solution` | 编译当前解决方案，返回错误/警告列表 |
| `get_active_document` | 获取当前在 VS 里打开、正在编辑的文件内容 |
| `run_command` | 在解决方案目录下执行任意 shell 命令（**默认关闭**，需要去 工具→选项→Agent Copilot 里勾选"允许执行 Shell 命令"才会启用） |

所有文件类工具都会校验路径不能跳出解决方案目录（防止模型误操作到系统其它地方）。

## 四、流式输出 与 改动前确认（已实现）

- **流式输出**：`OpenAiClient.ChatCompletionStreamAsync` 用 SSE（`stream: true`）方式请求，
  每收到一段文本增量就通过事件回调到 UI，实现打字机效果。如果对接的服务其实不支持真正的流式
  （比如一次性返回整段 JSON、Content-Type 不是 `text/event-stream`），代码里做了兜底：
  会自动尝试把整段响应当普通 JSON 解析，只是这种情况下就没有逐字效果了，一次性整段显示。
- **改动前确认**：`write_file` 和 `search_replace_in_file` 在真正落盘前，会调用一个确认回调，
  弹出一个对话框，用绿色/红色高亮展示"改之前 vs 改之后"的逐行 diff，你点「批准」才会写入，
  点「拒绝」的话该次修改就作废（工具会告诉模型"用户拒绝了"，模型可以据此调整方案）。
  弹窗里还有个「本次会话不再询问」的勾选框，勾上之后本次对话里后续的改动都会自动放行，
  适合你已经看过前几次改动、比较信任的情况下加速迭代。

对应的 diff 算法是一个简单的行级 LCS 实现（`Agent/DiffUtil.cs`），对超大文件（超过 1500 行）
会跳过逐行比对、直接展示"旧内容 / 新内容"，避免比较算法太慢或太占内存。

## 五、多会话 与 多模型提供商（已实现）

- **多会话**：每个会话有自己独立的对话历史和显示记录，互不干扰；「新建会话」开一个全新上下文，
  「删除」移除当前会话（如果只剩一个会话，删除后会自动开一个新的空会话，保证至少有一个）。
  **会话不会持久化**——关掉 VS 或者关掉工具窗口再重新打开，之前的会话就没了，只在当前这次
  VS 会话期间保留在内存里。
- **多模型提供商**：可以新增任意多个"名称 + Base URL + API Key + Model"的组合，存在
  `Tools -> Options -> Agent Copilot` 背后（一个 JSON 字符串，不建议手改），用下拉框随时切换。
  切换提供商不会清空当前对话，下一条消息就会用新选的提供商去请求。
- **视觉风格**：照着 Claude 官网的配色和排版感觉调的——暖白背景、用户消息是右对齐的浅米色气泡、
  Agent 回复是无边框纯文本、工具调用/结果是浅灰色小方块、主按钮是橙棕色（Claude 标志性的
  terracotta 色）。都是 WPF 原生控件 + 简单的 Style/DataTrigger，没有引入额外的 UI 库。

## 六、已知限制 / 后续可以扩展的方向

- **会话、"本次会话不再询问"都不持久化**：只在内存里，重开 VS 就没了；模型提供商列表会持久化
  （存在 VS 用户设置里），下次打开还在。
- **API Key 明文存储**：存在 VS 的用户设置里（`工具 -> 选项 -> Agent Copilot`），没有加密。
  不要在共享机器上存放高权限 Key。
- **没有历史裁剪**：单个会话的多轮对话上下文会一直增长，目前没有做裁剪/摘要，长任务用久了
  可能超出模型的上下文长度。
- **工具调用的流式分片依赖服务商实现**：大部分 OpenAI 兼容服务的 tool_calls 流式分片格式和
  官方 OpenAI 基本一致（按 index 累加 name/arguments），但不排除个别第三方服务实现有差异。
- **同一时刻只能有一个会话在跑**：发消息时如果 Agent 正在处理上一个任务（不管是哪个会话），
  新建/删除会话、切换提供商、再发一条消息都会被忽略，等当前这轮跑完再操作。
- **工具集可以按需继续加**：比如"重命名符号"、"运行单个单元测试"、"读取 Git diff"等，
  按照 `IAgentTool` 接口再写一个类、注册进 `AgentEngine` 的 `_tools` 列表即可。

## 七、目录结构

```
AgentVsix.sln
src/AgentVsix/
  AgentVsix.csproj
  source.extension.vsixmanifest      VSIX 清单
  AgentVsixPackage.cs                插件入口
  AgentVsixPackage.vsct              菜单命令定义
  ChatItem.cs                        一条聊天记录的显示模型
  ChatSession.cs                     一个独立会话（历史 + 显示记录 + 自动批准开关）
  Commands/ShowAgentWindowCommand.cs 显示工具窗口的命令
  Options/AgentOptionsPage.cs        设置页（Agent 行为参数 + 提供商列表持久化）
  Options/ModelProvider.cs           单个模型提供商的配置
  Dialogs/ConfirmDiffWindow.xaml(.cs)  改动确认弹窗
  Dialogs/ProviderEditWindow.xaml(.cs) 新增/编辑提供商弹窗
  ToolWindows/AgentToolWindow.cs             工具窗口容器
  ToolWindows/AgentToolWindowControl.xaml(.cs) 聊天界面（会话+提供商管理+对话）
  Agent/OpenAiClient.cs              OpenAI 兼容接口客户端

  Agent/AgentEngine.cs               Agent 主循环（工具调用驱动）
  Agent/Tools/*.cs                   各个具体工具实现
```
