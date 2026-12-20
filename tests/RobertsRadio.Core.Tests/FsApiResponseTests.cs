using RobertsRadio.Core.FsApi;

namespace RobertsRadio.Core.Tests;

public class FsApiResponseTests
{
    [Test]
    public void Parse_CreateSession_Response_ReadsSessionIdElement()
    {
        const string XML = "<fsapiResponse><status>FS_OK</status><sessionId>1650522428</sessionId></fsapiResponse>";

        var response = FsApiResponse.Parse(XML);

        Assert.That(response.Status, Is.EqualTo("FS_OK"));
        Assert.That(response.IsOk, Is.True);
        Assert.That(response.Root.Element("sessionId")?.Value, Is.EqualTo("1650522428"));
        Assert.That(response.Value, Is.Null);
    }

    [Test]
    public void Parse_Get_Response_ReadsTypedValue()
    {
        const string XML = "<fsapiResponse><status>FS_OK</status><value><u32>3</u32></value></fsapiResponse>";

        var response = FsApiResponse.Parse(XML);

        Assert.That(response.IsOk, Is.True);
        Assert.That(response.Value, Is.Not.Null);
        Assert.That(response.Value!.Type, Is.EqualTo("u32"));
        Assert.That(response.Value.AsInt32(), Is.EqualTo(3));
    }

    [Test]
    public void Parse_ListResponse_ReadsItemsAndFields()
    {
        const string XML = """
            <fsapiResponse>
            <status>FS_OK</status>
            <item key="0">
            <field name="name"><c8_array>Boot</c8_array></field>
            <field name="type"><u8>0</u8></field>
            <field name="subtype"><u8>0</u8></field>
            </item>
            <item key="3">
            <field name="name"><c8_array>song.mp3</c8_array></field>
            <field name="type"><u8>1</u8></field>
            <field name="subtype"><u8>3</u8></field>
            </item>
            </fsapiResponse>
            """;

        var response = FsApiListResponse.Parse(XML);

        Assert.That(response.Status, Is.EqualTo("FS_OK"));
        Assert.That(response.Items, Has.Count.EqualTo(2));
        Assert.That(response.Items[0].Key, Is.EqualTo("0"));
        Assert.That(response.Items[0].Fields["name"].AsString(), Is.EqualTo("Boot"));
        Assert.That(response.Items[0].Fields["type"].AsInt32(), Is.EqualTo(0));
        Assert.That(response.Items[1].Fields["name"].AsString(), Is.EqualTo("song.mp3"));
        Assert.That(response.Items[1].Fields["type"].AsInt32(), Is.EqualTo(1));
    }
}
