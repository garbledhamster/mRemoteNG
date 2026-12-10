using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing.Design;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Connection.Protocol.Http;
using mRemoteNG.Plugins;
using mRemoteNG.Resources.Language;
using mRemoteNG.Tools;
using mRemoteNG.UI.Controls.ConnectionInfoPropertyGrid;

namespace mRemoteNG.Connection;

internal sealed class PluginAwareConnectionTypeDescriptor(ICustomTypeDescriptor parent, ConnectionInfo connectionInfo)
    : CustomTypeDescriptor(parent)
{
    private readonly ConnectionInfo _connectionInfo = connectionInfo;

    public override PropertyDescriptorCollection GetProperties()
    {
        return GetProperties([]);
    }

    public override PropertyDescriptorCollection GetProperties(System.Attribute[] attributes)
    {
        List<PropertyDescriptor> descriptors = [];
        foreach (PropertyDescriptor descriptor in base.GetProperties(attributes))
        {
            descriptors.Add(descriptor);
        }

        if (!_connectionInfo.IsContainer && !_connectionInfo.IsDefault && !_connectionInfo.IsQuickConnect &&
            WebConnectionAddress.IsWebProtocol(_connectionInfo.Protocol))
        {
            descriptors.Add(new WebConnectionOption<bool>(
                nameof(ConnectionInfo.OpenInDefaultBrowser), nameof(Language.OpenInDefaultBrowser),
                nameof(Language.PropertyDescriptionOpenInDefaultBrowser), false,
                connection => connection.OpenInDefaultBrowser, (connection, value) => connection.OpenInDefaultBrowser = value,
                new EditorAttribute(typeof(CheckBoxEditor), typeof(UITypeEditor))));

            if (_connectionInfo.Protocol == ProtocolType.HTTPS)
            {
                descriptors.Add(new WebConnectionOption<string>(
                    nameof(ConnectionInfo.HttpsCertificateSha256), nameof(Language.HttpCertificatePin),
                    nameof(Language.PropertyDescriptionHttpCertificatePin), string.Empty,
                    connection => connection.HttpsCertificateSha256, (connection, value) => connection.HttpsCertificateSha256 = value));
            }
        }

        foreach (var definition in App.Runtime.PluginService.GetConnectionPropertyDefinitions(_connectionInfo))
        {
            descriptors.Add(new PluginConnectionPropertyDescriptor(definition));
        }

        return new PropertyDescriptorCollection([.. descriptors], true);
    }

    private sealed class WebConnectionOption<T>(string name, string displayName, string description, T defaultValue,
        Func<ConnectionInfo, T> get, Action<ConnectionInfo, T> set, params Attribute[] editorAttributes)
        : PropertyDescriptor(name,
        [
            new LocalizedAttributes.LocalizedCategoryAttribute(nameof(Language.Miscellaneous), 7),
            new LocalizedAttributes.LocalizedDisplayNameAttribute(displayName),
            new LocalizedAttributes.LocalizedDescriptionAttribute(description),
            .. editorAttributes
        ])
    {
        public override Type ComponentType => typeof(ConnectionInfo);
        public override Type PropertyType => typeof(T);
        public override bool IsReadOnly => false;
        public override bool CanResetValue(object component) => ShouldSerializeValue(component);
        public override object GetValue(object component) => get((ConnectionInfo)component);
        public override void ResetValue(object component) => SetValue(component, defaultValue);
        public override bool ShouldSerializeValue(object component) =>
            !EqualityComparer<T>.Default.Equals(get((ConnectionInfo)component), defaultValue);

        public override void SetValue(object component, object value)
        {
            set((ConnectionInfo)component, value is T typedValue ? typedValue : defaultValue);
            OnValueChanged(component, EventArgs.Empty);
        }
    }
}
