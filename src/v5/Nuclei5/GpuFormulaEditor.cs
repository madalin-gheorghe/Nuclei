using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nuclei5
{
    internal sealed class GpuFormulaEditor : Form
    {
        readonly TextBox expression;
        readonly Label validation;
        readonly Button accept;
        readonly string[] variables;

        internal string Expression => expression.Text.Trim();

        internal GpuFormulaEditor(string initialExpression, string[] variables)
        {
            this.variables = variables;
            Text = "GPU Formula";
            ClientSize = new Size(620, 310);
            MinimumSize = new Size(570, 305);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.Font;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 0, 0, 6) };
            AddTool(tools, "+", " + ");
            AddTool(tools, "−", " - ");
            AddTool(tools, "×", " * ");
            AddTool(tools, "÷", " / ");
            AddTool(tools, "min", "min(", ", 0)");
            AddTool(tools, "max", "max(", ", 0)");
            AddTool(tools, "abs", "abs(", ")");
            AddTool(tools, "clamp", "clamp(", ", 0, 1)");
            AddTool(tools, "history", "history(", ", 1)");
            layout.Controls.Add(tools, 0, 0);
            layout.SetColumnSpan(tools, 2);

            var editorGroup = new GroupBox { Text = "Expression", Dock = DockStyle.Fill, Padding = new Padding(8) };
            expression = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical,
                Font = new Font(FontFamily.GenericMonospace, 11), Text = initialExpression, MaxLength = 512,
                AccessibleName = "GPU expression" };
            editorGroup.Controls.Add(expression);
            layout.Controls.Add(editorGroup, 0, 1);

            var variableGroup = new GroupBox { Text = "Variables", Dock = DockStyle.Fill, Padding = new Padding(8) };
            var names = new ListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, AccessibleName = "Formula variables" };
            names.Items.AddRange(variables);
            names.DoubleClick += (_, __) => InsertVariable(names);
            names.KeyDown += (_, args) =>
            {
                if (args.KeyCode != Keys.Enter) return;
                InsertVariable(names);
                args.SuppressKeyPress = true;
            };
            variableGroup.Controls.Add(names);
            layout.Controls.Add(variableGroup, 1, 1);

            validation = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
                AccessibleName = "Expression validation" };
            layout.Controls.Add(validation, 0, 2);
            layout.SetColumnSpan(validation, 2);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
            accept = new Button { Text = "OK", DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
            actions.Controls.Add(cancel);
            actions.Controls.Add(accept);
            layout.Controls.Add(actions, 0, 3);
            layout.SetColumnSpan(actions, 2);
            AcceptButton = accept;
            CancelButton = cancel;

            expression.TextChanged += (_, __) => ValidateSyntax();
            ActiveControl = expression;
            expression.SelectAll();
            ValidateSyntax();
        }

        void AddTool(FlowLayoutPanel tools, string caption, string prefix, string suffix = null)
        {
            var button = new Button { Text = caption, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(32, 26) };
            button.Click += (_, __) =>
            {
                if (suffix == null) expression.SelectedText = prefix;
                else expression.SelectedText = prefix + (expression.SelectionLength > 0 ? expression.SelectedText : FirstVariable) + suffix;
                expression.Focus();
            };
            tools.Controls.Add(button);
        }

        string FirstVariable => variables.Length == 0 ? "0" : variables[0];

        void InsertVariable(ListBox names)
        {
            if (!(names.SelectedItem is string name)) return;
            expression.SelectedText = name;
            expression.Focus();
        }

        void ValidateSyntax()
        {
            try
            {
                GpuRecipeExpression.Parse(Expression, variables);
                validation.Text = "Expression syntax is valid.";
                validation.ForeColor = SystemColors.ControlText;
                accept.Enabled = true;
            }
            catch (FormatException error)
            {
                validation.Text = error.Message;
                validation.ForeColor = Color.Firebrick;
                accept.Enabled = false;
            }
        }
    }
}
