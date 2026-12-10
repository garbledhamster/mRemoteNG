using System.ComponentModel;
using System.Drawing.Design;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Connection.Protocol.Http;
using mRemoteNG.UI.Controls.ConnectionInfoPropertyGrid;
using NUnit.Framework;

namespace mRemoteNGTests.Connection;

public class WebConnectionAddressTests
{
    [Test]
    public void WebOptionsAppearOnlyOnTheirSupportedSavedConnections()
    {
        var connection = new ConnectionInfo { Protocol = ProtocolType.HTTP };
        var http = TypeDescriptor.GetProperties(connection);
        var checkbox = http[nameof(ConnectionInfo.OpenInDefaultBrowser)];

        Assert.That(checkbox.Category.Trim(), Is.EqualTo("Miscellaneous"));
        Assert.That(checkbox.GetEditor(typeof(UITypeEditor)), Is.TypeOf<CheckBoxEditor>());
        Assert.That(checkbox.GetValue(connection), Is.False);
        checkbox.SetValue(connection, true);
        Assert.That(connection.OpenInDefaultBrowser, Is.True);
        Assert.That(http[nameof(ConnectionInfo.HttpsCertificateSha256)], Is.Null);

        connection.Protocol = ProtocolType.HTTPS;
        Assert.That(TypeDescriptor.GetProperties(connection)[nameof(ConnectionInfo.HttpsCertificateSha256)], Is.Not.Null);

        connection.Protocol = ProtocolType.RDP;
        Assert.That(TypeDescriptor.GetProperties(connection)[nameof(ConnectionInfo.OpenInDefaultBrowser)], Is.Null);
        Assert.That(TypeDescriptor.GetProperties(DefaultConnectionInfo.Instance)[nameof(ConnectionInfo.OpenInDefaultBrowser)], Is.Null);
    }

    [TestCase("switch.local/admin?view=ports#status", ProtocolType.HTTPS, 8443, "https://switch.local:8443/admin?view=ports#status")]
    [TestCase("https://switch.local:9443/admin", ProtocolType.HTTPS, 443, "https://switch.local:9443/admin")]
    [TestCase("switch.local:9443", ProtocolType.HTTPS, 8443, "https://switch.local:8443/")]
    [TestCase("2001:db8::1/admin", ProtocolType.HTTP, 8080, "http://[2001:db8::1]:8080/admin")]
    [TestCase("HTTP://router.local/", ProtocolType.HTTP, 80, "http://router.local/")]
    [TestCase("router.local/find?q=https://example.com/", ProtocolType.HTTPS, 443, "https://router.local/find?q=https://example.com/")]
    public void CreatesWebAddress(string hostname, ProtocolType protocol, int port, string expected)
    {
        Assert.That(WebConnectionAddress.TryCreate(hostname, protocol, port, out var address), Is.True);
        Assert.That(address.AbsoluteUri, Is.EqualTo(expected));
    }

    [TestCase(null, 443)]
    [TestCase("//host.local", 443)]
    [TestCase("https:///host.local", 443)]
    [TestCase("http://host.local/", 443)]
    [TestCase("file:///c:/windows", 443)]
    [TestCase("https://user:password@host.local", 443)]
    [TestCase("https://host.local\n/path", 443)]
    [TestCase("https://host.local\\path", 443)]
    [TestCase("host.local", 0)]
    [TestCase("host.local", 65536)]
    public void RejectsInvalidHttpsAddress(string hostname, int port)
    {
        Assert.That(WebConnectionAddress.TryCreate(hostname, ProtocolType.HTTPS, port, out var address), Is.False);
        Assert.That(address, Is.Null);
    }
}
