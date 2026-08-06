using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AgentVsix.Agent;
using AgentVsix.Dialogs;
using Microsoft.VisualStudio.Shell;

namespace AgentVsix
{
    public partial class AgentToolWindowControl : UserControl
    {
        private readonly AgentVsixPackage _package;

        private readonly ObservableCollection<ChatSession> _sessions = new ObservableCollection<ChatSession>();
        private readonly ObservableCollection<ModelProvider> _providers = new ObservableCollection<ModelProvider>();

        private ChatSession CurrentSession => SessionCombo.SelectedItem as ChatSession;
        private ModelProvider CurrentProvider => ProviderCombo.SelectedItem as ModelProvider;

        // 注意：不再有全局的"是否正在运行"标志。运行状态挂在每个 ChatSession 自己身上
        // （session.RunningCts / session.IsRunning），这样一个会话在生成回复时，
        // 切换到别的会话、新建会话、切换模型提供商都不受影响，互不阻塞。
        private bool _isLoadingUi;

        // ---- 流式输出的"攒批 + 低优先级"刷新 ----
        // 网络回调在后台线程，原来每个文字增量都同步 Dispatcher.Invoke 以 Normal 优先级抢 UI 线程。
        // WPF 里 Normal 优先级比鼠标点击(Input)还高，流式输出飞快时点击就一直排后面，界面像卡死。
        // 现在增量先在这里攒批，整个 UI 只保留一个待执行的 Background 优先级刷新；
        // Background 比 Input 低，点击/滚动这类交互永远能插队先处理。
        private readonly object _uiUpdateGate = new object();
        private readonly Dictionary<ChatSession, StringBuilder> _pendingDeltas = new Dictionary<ChatSession, StringBuilder>();
        private readonly Dictionary<ChatSession, string> _pendingDeltaProviders = new Dictionary<ChatSession, string>();
        private readonly List<Action> _pendingUiEvents = new List<Action>();
        private bool _uiFlushQueued;

        public AgentToolWindowControl(AgentVsixPackage package)
        {
            InitializeComponent();
            _package = package;

            SessionCombo.ItemsSource = _sessions;
            ProviderCombo.ItemsSource = _providers;

            LoadProvidersFromOptions();
            LoadThemeFromOptions();
            NewSession();
        }

        // ============ 会话管理 ============

        private void NewSession()
        {
            var session = new ChatSession();
            _sessions.Add(session);
            SessionCombo.SelectedItem = session;
        }

        private void OnNewSessionClick(object sender, RoutedEventArgs e)
        {
            // 新建会话不受其他会话是否在生成回复影响，随时可以开新的。
            NewSession();
        }

        private void OnDeleteSessionClick(object sender, RoutedEventArgs e)
        {
            var current = CurrentSession;
            if (current == null) return;

            if (current.IsRunning)
            {
                MessageBox.Show("这个会话正在生成回复，请先点「停止」再删除。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            _sessions.Remove(current);
            if (_sessions.Count == 0)
            {
                NewSession();
            }
            else
            {
                SessionCombo.SelectedIndex = _sessions.Count - 1;
            }
        }

        private void OnSessionSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var session = CurrentSession;
            ChatItems.ItemsSource = session?.Items;
            UpdateSendButtonForCurrentSession();
        }

        /// <summary>把发送按钮的文字/可用状态同步成当前显示会话的运行状态：运行中显示"停止"，否则"发送"。</summary>
        private void UpdateSendButtonForCurrentSession()
        {
            bool running = CurrentSession?.IsRunning == true;
            SendButton.Content = running ? "停止" : "发送";
            SendButton.IsEnabled = true;
        }

        // ============ 模型提供商管理 ============

        private void LoadProvidersFromOptions()
        {
            _isLoadingUi = true;
            var options = _package?.GetOptions();
            _providers.Clear();
            if (options != null)
            {
                foreach (var p in options.GetProviders())
                {
                    _providers.Add(p);
                }
            }
            RefreshProviderHint();

            if (_providers.Count > 0)
            {
                var selected = _providers.FirstOrDefault(p => p.Name == options?.SelectedProviderName) ?? _providers[0];
                ProviderCombo.SelectedItem = selected;
            }
            _isLoadingUi = false;
        }

        private void RefreshProviderHint()
        {
            ProviderHintText.Visibility = _providers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void PersistProviders()
        {
            var options = _package?.GetOptions();
            if (options == null) return;

            options.SetProviders(_providers);
            options.SelectedProviderName = CurrentProvider?.Name ?? "";
            options.SaveSettingsToStorage();
        }

        private void OnProviderSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingUi) return;
            PersistProviders();
        }

        private void OnAddProviderClick(object sender, RoutedEventArgs e)
        {
            var dlg = new ProviderEditWindow(null);
            if (dlg.ShowDialog() == true && dlg.Result != null)
            {
                _providers.Add(dlg.Result);
                RefreshProviderHint();
                ProviderCombo.SelectedItem = dlg.Result;
                PersistProviders();
            }
        }

        private void OnEditProviderClick(object sender, RoutedEventArgs e)
        {
            var existing = CurrentProvider;
            if (existing == null)
            {
                MessageBox.Show("先在上面选一个提供商再编辑。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dlg = new ProviderEditWindow(existing);
            if (dlg.ShowDialog() == true && dlg.Result != null)
            {
                int index = _providers.IndexOf(existing);
                _providers[index] = dlg.Result;
                ProviderCombo.SelectedItem = dlg.Result;
                PersistProviders();
            }
        }

        private void OnDeleteProviderClick(object sender, RoutedEventArgs e)
        {
            var existing = CurrentProvider;
            if (existing == null) return;

            _providers.Remove(existing);
            RefreshProviderHint();
            if (_providers.Count > 0)
            {
                ProviderCombo.SelectedIndex = 0;
            }
            PersistProviders();
        }

        // ============ 设置齿轮 / 主题 ============

        private void OnSettingsGearClick(object sender, RoutedEventArgs e)
        {
            SettingsPopup.IsOpen = !SettingsPopup.IsOpen;
        }

        private void LoadThemeFromOptions()
        {
            _isLoadingUi = true;
            bool dark = _package?.GetOptions()?.DarkTheme ?? false;
            LightThemeRadio.IsChecked = !dark;
            DarkThemeRadio.IsChecked = dark;
            ApplyTheme(dark);
            _isLoadingUi = false;
        }

        private void OnThemeChanged(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUi) return;

            bool dark = DarkThemeRadio.IsChecked == true;
            ApplyTheme(dark);

            var options = _package?.GetOptions();
            if (options == null) return;
            options.DarkTheme = dark;
            options.SaveSettingsToStorage();
        }

        private void ApplyTheme(bool dark)
        {
            SetBrush("BgBrush", dark ? "#1E1E1C" : "#FAF9F5");
            SetBrush("SurfaceBrush", dark ? "#2A2A28" : "#FFFFFF");
            SetBrush("UserBubbleBrush", dark ? "#33322E" : "#F0EEE6");
            SetBrush("ToolBoxBrush", dark ? "#282826" : "#F5F4F0");
            SetBrush("ToolBorderBrush", dark ? "#3D3D39" : "#E5E4DF");
            SetBrush("TextPrimaryBrush", dark ? "#EDEBE4" : "#3D3D3A");
            SetBrush("TextSecondaryBrush", dark ? "#9C9A8E" : "#8A8778");
            SetBrush("ErrorBgBrush", dark ? "#3A2422" : "#FBEAE9");
            SetBrush("BorderBrush2", dark ? "#3D3D39" : "#E5E4DF");
        }

        private void SetBrush(string key, string hex)
        {
            try
            {
                var conv = ColorConverter.ConvertFromString(hex);
                if (!(conv is Color color)) return;

                if (Resources[key] is SolidColorBrush brush)
                {
                    // 如果对象已被冻结(只读)，不能直接修改它的属性；替换为新的可写刷子
                    if (brush.IsFrozen)
                    {
                        Resources[key] = new SolidColorBrush(color);
                    }
                    else
                    {
                        brush.Color = color;
                    }
                }
                else
                {
                    Resources[key] = new SolidColorBrush(color);
                }
            }
            catch
            {
                // 忽略解析失败或其他问题，保持现有资源不变
            }
        }

        // ============ 复制消息 ============

        private void OnCopyMessageClick(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ChatItem item && !string.IsNullOrEmpty(item.Text))
            {
                try { Clipboard.SetText(item.Text); }
                catch { /* 剪贴板偶尔被别的程序占用，忽略即可，不值得为此打断用户 */ }
            }
        }

        // ============ 发送 / Agent 主循环 ============

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                _ = SendCurrentInputAsync();
                e.Handled = true;
            }
        }

        private void OnSendClick(object sender, RoutedEventArgs e)
        {
            var session = CurrentSession;
            if (session != null && session.IsRunning)
            {
                // 正在生成回复时，这个按钮变成"停止"：取消当前请求，不重新发送。
                session.RunningCts?.Cancel();
                return;
            }
            _ = SendCurrentInputAsync();
        }

        private async Task SendCurrentInputAsync()
        {
            var session = CurrentSession;
            if (session == null || session.IsRunning) return;

            string userText = InputBox.Text?.Trim();
            if (string.IsNullOrEmpty(userText)) return;

            var provider = CurrentProvider;
            if (provider == null)
            {
                AppendLine(session, "system", "请先点右上角齿轮，新增并选中一个模型提供商后再发送。");
                return;
            }
            if (provider.AuthMode == ProviderAuthMode.ApiKey &&
                (string.IsNullOrWhiteSpace(provider.BaseUrl) || string.IsNullOrWhiteSpace(provider.Model)))
            {
                AppendLine(session, "system", "当前提供商缺少 Base URL / Model 配置，请编辑后再发送。");
                return;
            }
            if (provider.AuthMode == ProviderAuthMode.LoginToken &&
                (string.IsNullOrWhiteSpace(provider.LoginUrl) || string.IsNullOrWhiteSpace(provider.ChatUrl) ||
                 string.IsNullOrWhiteSpace(provider.Username)))
            {
                AppendLine(session, "system", "当前提供商缺少登录地址 / 聊天地址 / 账号配置，请编辑后再发送。");
                return;
            }

            var options = _package?.GetOptions();
            if (options == null) return;

            // 回复气泡要显示是哪个提供商/模型答的（问题里提到的"我需要知道是哪个 AI 在回答我"）。
            string providerLabel = provider.AuthMode == ProviderAuthMode.LoginToken
                ? provider.Name
                : string.IsNullOrWhiteSpace(provider.Model) ? provider.Name : $"{provider.Name} · {provider.Model}";

            InputBox.Clear();
            AppendLine(session, "user", userText);
            session.History.Add(new Newtonsoft.Json.Linq.JObject { ["role"] = "user", ["content"] = userText });

            if (!session.HasUserMessage)
            {
                session.HasUserMessage = true;
                session.Title = userText.Length > 14 ? userText.Substring(0, 14) + "…" : userText;
                SessionCombo.Items.Refresh();
            }

            session.RunningCts = new CancellationTokenSource();
            session.ActiveAssistantItem = null;
            if (ReferenceEquals(session, CurrentSession)) UpdateSendButtonForCurrentSession();

            try
            {
                var engine = new AgentEngine(options, (path, oldC, newC) => ConfirmChangeAsync(session, path, oldC, newC));
                engine.Step += (s, e) => OnAgentStep(session, e, providerLabel);

                using (IChatClient client = CreateChatClient(provider, session))
                {
                    await engine.RunAsync(client, session.History, session.RunningCts.Token);
                }
            }
            catch (OperationCanceledException)
            {
                AppendLine(session, "system", "已停止。");
            }
            catch (Exception ex)
            {
                AppendLine(session, "error", ex.Message);
            }
            finally
            {
                session.ActiveAssistantItem = null;
                session.RunningCts?.Dispose();
                session.RunningCts = null;
                if (ReferenceEquals(session, CurrentSession)) UpdateSendButtonForCurrentSession();
            }
        }

        /// <summary>
        /// 按提供商的接入方式选择对应的 client 实现。LoginToken 模式下用 session.Id 当 chatflow
        /// 的 session_id，保证同一个对话窗口的多轮消息落在服务端同一个会话上下文里。
        /// </summary>
        private static IChatClient CreateChatClient(ModelProvider provider, ChatSession session)
        {
            if (provider.AuthMode == ProviderAuthMode.LoginToken)
            {
                return new ChatflowClient(provider, session.Id.ToString());
            }
            return new OpenAiClient(provider.BaseUrl, provider.ApiKey, provider.Model);
        }

        /// <summary>
        /// 传给 AgentEngine 的确认回调：在写文件 / 替换前弹出 diff 窗口，等待用户点击批准或拒绝。
        /// "本次会话不再询问" 的开关是挂在具体这个 ChatSession 上的，切到别的会话不会继承。
        /// </summary>
        private async Task<bool> ConfirmChangeAsync(ChatSession session, string filePath, string oldContent, string newContent)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

            if (session.AutoApproveChanges)
            {
                return true;
            }

            var dialog = new ConfirmDiffWindow(filePath, oldContent, newContent);
            bool? result = dialog.ShowDialog();
            if (dialog.AlwaysApprove)
            {
                session.AutoApproveChanges = true;
            }
            return result == true;
        }

        private void OnAgentStep(ChatSession session, AgentStepEventArgs e, string providerLabel)
        {
            // 只在后台线程往缓冲区里攒批/入队，绝不在这里同步跳 UI 线程。
            switch (e.Kind)
            {
                case "assistant_delta":
                    QueueAssistantDelta(session, e.Text, providerLabel);
                    break;

                case "assistant_final":
                    QueueUiEvent(() => { session.ActiveAssistantItem = null; });
                    break;

                case "tool_call":
                    QueueUiEvent(() =>
                    {
                        session.ActiveAssistantItem = null;
                        AppendLine(session, "tool_call", e.Text);
                    });
                    break;

                case "tool_result":
                    QueueUiEvent(() => AppendLine(session, "tool_result", e.Text));
                    break;

                case "error":
                    QueueUiEvent(() =>
                    {
                        session.ActiveAssistantItem = null;
                        AppendLine(session, "error", e.Text);
                    });
                    break;
            }
        }

        /// <summary>
        /// 文字增量攒批：把增量追加到对应会话的缓冲区，只有缓冲区从空变非空时
        /// 才投递一次 Background 优先级的刷新；此后来的增量都只往缓冲区里累积，
        /// 不新增 Dispatcher 操作，从而"同一时刻最多只有一个待处理的 UI 更新"。
        /// </summary>
        private void QueueAssistantDelta(ChatSession session, string text, string providerLabel)
        {
            bool schedule = false;
            lock (_uiUpdateGate)
            {
                if (!_pendingDeltas.TryGetValue(session, out var sb))
                {
                    sb = new StringBuilder();
                    _pendingDeltas[session] = sb;
                }
                sb.Append(text);
                _pendingDeltaProviders[session] = providerLabel;

                if (!_uiFlushQueued)
                {
                    _uiFlushQueued = true;
                    schedule = true;
                }
            }
            if (schedule)
            {
                ScheduleUiFlush();
            }
        }

        /// <summary>非增量事件（结束/工具/错误）也统一排队，等 UI 线程空闲时再执行，避免抢输入事件。</summary>
        private void QueueUiEvent(Action action)
        {
            bool schedule = false;
            lock (_uiUpdateGate)
            {
                _pendingUiEvents.Add(action);
                if (!_uiFlushQueued)
                {
                    _uiFlushQueued = true;
                    schedule = true;
                }
            }
            if (schedule)
            {
                ScheduleUiFlush();
            }
        }

        /// <summary>
        /// 用低于 Input 的 Background 优先级投递刷新操作。同一个 flush 里先应用所有攒批的增量，
        /// 再执行排队的普通事件，保证 assistant_final 清空气泡一定发生在最后一段文字显示之后。
        /// </summary>
        private void ScheduleUiFlush()
        {
            try
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(FlushUiUpdates));
            }
            catch (InvalidOperationException)
            {
                // 窗口正在关闭，Dispatcher 已停止：放弃这次刷新，并把标志复位，避免以后一直不刷新。
                lock (_uiUpdateGate)
                {
                    _uiFlushQueued = false;
                }
            }
        }

        private void FlushUiUpdates()
        {
            KeyValuePair<ChatSession, StringBuilder>[] deltas;
            Dictionary<ChatSession, string> providers;
            Action[] events;

            lock (_uiUpdateGate)
            {
                deltas = _pendingDeltas.ToArray();
                _pendingDeltas.Clear();
                providers = new Dictionary<ChatSession, string>(_pendingDeltaProviders);
                _pendingDeltaProviders.Clear();
                events = _pendingUiEvents.ToArray();
                _pendingUiEvents.Clear();
                _uiFlushQueued = false;
            }

            foreach (var kv in deltas)
            {
                string text = kv.Value.ToString();
                if (text.Length == 0) continue;

                string label;
                providers.TryGetValue(kv.Key, out label);
                ApplyAssistantDelta(kv.Key, text, label);
            }
            foreach (var evt in events)
            {
                evt();
            }
        }

        /// <summary>把攒批的一段文本追加到会话当前的 assistant 气泡（必须在 UI 线程调用）。</summary>
        private void ApplyAssistantDelta(ChatSession session, string text, string providerLabel)
        {
            if (session == null) return;

            if (session.ActiveAssistantItem == null ||
                !ReferenceEquals(session.ActiveAssistantItem, session.Items.LastOrDefault()))
            {
                session.ActiveAssistantItem = new ChatItem { Role = "assistant", Text = "", SourceLabel = providerLabel };
                session.Items.Add(session.ActiveAssistantItem);
            }
            session.ActiveAssistantItem.Text += text;
            if (ReferenceEquals(session, CurrentSession))
            {
                ChatScroll.ScrollToBottom();
            }
        }

        private void AppendLine(ChatSession session, string role, string text)
        {
            session.Items.Add(new ChatItem { Role = role, Text = text });
            if (ReferenceEquals(session, CurrentSession))
            {
                ChatScroll.ScrollToBottom();
            }
        }
    }
}
