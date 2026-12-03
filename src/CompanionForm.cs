using System.Windows.Forms;

namespace WhaleCompanion
{
    internal class CompanionForm : Form
    {
        protected override void SetVisibleCore(bool value)
        {
            if (!value || Visible || !Enabled || !ShowWithoutActivation)
            {
                base.SetVisibleCore(value);
                return;
            }

            // WinForms can call SetFocus after showing a window with SW_SHOWNOACTIVATE.
            // Windows ignores that request while the window is disabled.
            Enabled = false;
            try { base.SetVisibleCore(true); }
            finally { Enabled = true; }
        }
    }
}
