using System;
using System.ComponentModel;
using System.Drawing.Design;
using System.Windows.Forms;
using System.Windows.Forms.Design;
using System.Windows.Forms.VisualStyles;

namespace mRemoteNG.UI.Controls.ConnectionInfoPropertyGrid
{
    public class CheckBoxEditor : UITypeEditor
    {
        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext context) => UITypeEditorEditStyle.DropDown;

        public override bool GetPaintValueSupported(ITypeDescriptorContext context) => true;

        public override void PaintValue(PaintValueEventArgs e)
        {
            var state = e.Value is true ? CheckBoxState.CheckedNormal : CheckBoxState.UncheckedNormal;
            var location = e.Bounds.Location;
            location.Y += (e.Bounds.Height - CheckBoxRenderer.GetGlyphSize(e.Graphics, state).Height) / 2;
            CheckBoxRenderer.DrawCheckBox(e.Graphics, location, state);
        }

        public override object EditValue(ITypeDescriptorContext context, IServiceProvider provider, object value)
        {
            if (provider?.GetService(typeof(IWindowsFormsEditorService)) is not IWindowsFormsEditorService editor)
                return value;

            using var checkBox = new CheckBox
            {
                AutoSize = true,
                Checked = value is true,
                Text = context?.PropertyDescriptor?.DisplayName ?? string.Empty,
            };
            checkBox.CheckedChanged += (_, _) => editor.CloseDropDown();
            editor.DropDownControl(checkBox);
            return checkBox.Checked;
        }
    }
}
