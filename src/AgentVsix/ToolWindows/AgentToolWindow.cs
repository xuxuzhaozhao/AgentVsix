using System;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Shell;

namespace AgentVsix
{
    [Guid("e5f6a7b8-3456-4c7d-9e0f-cdef01234567")]
    public class AgentToolWindow : ToolWindowPane
    {
        public AgentToolWindow() : base(null)
        {
            this.Caption = "花都吴彦祖";
        }

        protected override void Initialize()
        {
            base.Initialize();
            // Package 属性在 Initialize 之后由框架赋值完毕，这里取用是安全的。
            this.Content = new AgentToolWindowControl(this.Package as AgentVsixPackage);
        }
    }
}
