namespace DigisensusRecorder.Core.Tests;

public class AgentJsonTests
{
    [Fact]
    public void ResultsAreShownIndentedWithSortedKeysAndPlainSlashes()
    {
        var result = Assert.NotNull(AgentJson.Object(
            """{"total":2,"path":"C:\\Music\\a/b.ogg","levels":{"me":0.5,"them":0.25},"tags":["Clients"],"busy":false,"notes":null,"big":9007199254740993,"empty":{}}"""));

        Assert.Equal(string.Join("\n",
        [
            "{",
            "  \"big\" : 9007199254740993,",
            "  \"busy\" : false,",
            "  \"empty\" : {",
            "",
            "  },",
            "  \"levels\" : {",
            "    \"me\" : 0.5,",
            "    \"them\" : 0.25",
            "  },",
            "  \"notes\" : null,",
            "  \"path\" : \"C:\\\\Music\\\\a/b.ogg\",",
            "  \"tags\" : [",
            "    \"Clients\"",
            "  ],",
            "  \"total\" : 2",
            "}",
        ]), AgentJson.Render(result));
    }

    [Fact]
    public void ABareValueIsShownAsItIs()
    {
        Assert.Equal("done", AgentJson.Render(Assert.NotNull(AgentJson.Member(Assert.NotNull(AgentJson.Object("""{"state":"done"}""")), "state"))));
        Assert.Equal("42", AgentJson.Render(Assert.NotNull(AgentJson.Member(Assert.NotNull(AgentJson.Object("""{"count":42}""")), "count"))));
    }

    [Fact]
    public void MembersOfAnythingButAnObjectAreEmpty()
    {
        Assert.Empty(AgentJson.Members(null));
        Assert.Empty(AgentJson.Members(AgentJson.Member(Assert.NotNull(AgentJson.Object("""{"arguments":[1,2]}""")), "arguments")));
        var members = AgentJson.Members(AgentJson.Object("""{"id":7,"ratio":0.5,"title":"Kaina","done":true,"none":null,"list":[1,"a"]}"""));
        Assert.Equal(7L, members["id"]);
        Assert.Equal(0.5, members["ratio"]);
        Assert.Equal("Kaina", members["title"]);
        Assert.Equal(true, members["done"]);
        Assert.Null(members["none"]);
        Assert.Equal([1L, "a"], Assert.IsType<List<object?>>(members["list"]));
    }
}
