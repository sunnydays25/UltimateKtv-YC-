using System;
using System.Drawing;
using System.Windows.Forms;

namespace CrazyKTV_SongMgr
{
    /// <summary>
    /// Asks for one line of text, such as a new 名稱. 確定 runs <c>validate</c> first: a reason it gives is shown under
    /// the box and the dialog stays open. Laid out by size (AutoSize panels) so nothing is cut off at 150% 縮放.
    /// </summary>
    public sealed class TextInputDialog : Form
    {
        private readonly TextBox InputBox;
        private readonly Label ErrorLabel;
        private readonly Func<string, string> Validator;

        /// <param name="validate">Returns why the text is not allowed, or "" to accept it; null accepts anything.</param>
        public TextInputDialog(string title, string prompt, string text, int maxLength, Func<string, string> validate)
        {
            Validator = validate;

            Text = title;
            Font = new Font("微軟正黑體", 12F, FontStyle.Regular, GraphicsUnit.Point, 136);
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Dock = DockStyle.Fill };
            layout.Controls.Add(new Label { Text = prompt, AutoSize = true, Margin = new Padding(0, 0, 0, 6) });

            InputBox = new TextBox { Name = "TextInputDialog_TextBox", Text = text ?? "", MaxLength = maxLength, Width = 480, Margin = new Padding(0) };
            layout.Controls.Add(InputBox);

            ErrorLabel = new Label { Name = "TextInputDialog_Error_Label", AutoSize = true, ForeColor = Color.Red, Margin = new Padding(0, 6, 0, 0), Visible = false };
            layout.Controls.Add(ErrorLabel);

            var buttons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, Margin = new Padding(0, 12, 0, 0), WrapContents = false };
            var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel, Margin = new Padding(6, 0, 0, 0) };
            var ok = new Button { Text = "確定", AutoSize = true, Margin = new Padding(0) };
            ok.Click += Ok_Click;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            layout.Controls.Add(buttons);

            Controls.Add(layout);
            AcceptButton = ok;
            CancelButton = cancel;
            Shown += (s, e) => { InputBox.Focus(); InputBox.SelectAll(); };
        }

        /// <summary>The text as typed, once 確定 has accepted it.</summary>
        public string Value => InputBox.Text;

        private void Ok_Click(object sender, EventArgs e)
        {
            string error = Validator?.Invoke(InputBox.Text) ?? "";
            if (error != "")
            {
                ErrorLabel.Text = error;
                ErrorLabel.Visible = true;
                InputBox.Focus();
                return;
            }
            DialogResult = DialogResult.OK;
        }
    }
}
