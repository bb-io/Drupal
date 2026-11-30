using Apps.Drupal.Actions;
using Apps.Drupal.Models.Requests;
using Tests.Drupal.Base;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace Tests.Drupal;

[TestClass]
public class NodeSearchTests : TestBase
{
    [TestMethod]
    [DataRow("null")]
    [DataRow("false")]
    [DataRow("{\"href\":null}")]
    public async Task SearchNodes_StringLinkThenNullOrUnsupportedLink_StopsPagination(string finalLink)
    {
        using var server = WireMockServer.Start();
        server.Given(Request.Create().WithPath("/jsonapi").UsingGet()).RespondWith(Response.Create()
            .WithBody("{\"jsonapi\":{},\"links\":{\"node--article\":\"/jsonapi/node/article\"}}"));
        server.Given(Request.Create().WithPath("/jsonapi/node/article").UsingGet()).RespondWith(Response.Create()
            .WithBody("{\"data\":[{\"id\":\"first\",\"attributes\":{\"drupal_internal__nid\":1}}],\"links\":{\"next\":\"/jsonapi/node/second\"}}"));
        server.Given(Request.Create().WithPath("/jsonapi/node/second").UsingGet()).RespondWith(Response.Create()
            .WithBody($"{{\"data\":[{{\"id\":\"second\",\"attributes\":{{\"drupal_internal__nid\":2}}}}],\"links\":{{\"next\":{finalLink}}}}}"));

        var context = CreateInvocationContext(server.Urls[0], FixtureApiServer.ValidApiKey);
        var actions = new NodeActions(context, new FileManager(TestRoot, 11, nameof(NodeSearchTests)));

        var result = await actions.SearchNodes(new NodeSearchRequest());

        CollectionAssert.AreEqual(new[] { "1", "2" }, result.Nodes.Select(node => node.NodeId).ToArray());
        Assert.AreEqual(3, server.LogEntries.Count());
    }

    [TestMethod]
    public async Task SearchNodes_UpdatedCutoff_SkipsOlderPagesAndContinuesOtherContentTypes()
    {
        using var server = WireMockServer.Start();
        Map("/jsonapi", """
            {"jsonapi":{"version":"1.0"},"links":{"node--article":{"href":"/jsonapi/node/article"},"node--page":{"href":"/jsonapi/node/page"}}}
            """);
        Map("/jsonapi/node/article", """
            {
              "data":[{"id":"boundary","attributes":{"drupal_internal__nid":42,"changed":"2026-11-30T12:00:00Z","status":true}}],
              "links":{"next":{"href":"/jsonapi/node/article?sort=-changed&cursor=second"}}
            }
            """, request => request.WithParam("sort", "-changed"));
        Map("/jsonapi/node/article", """
            {
              "data":[{"id":"older","attributes":{"drupal_internal__nid":41,"changed":"2026-11-30T11:59:59Z","status":false}}],
              "links":{"next":{"href":"/jsonapi/node/article?sort=-changed&cursor=third"}}
            }
            """, request => request.WithParam("sort", "-changed").WithParam("cursor", "second"));
        Map("/jsonapi/node/page", """
            {"data":[{"id":"newer","attributes":{"drupal_internal__nid":43,"changed":"2026-11-30T13:00:00Z","status":true}}]}
            """, request => request.WithParam("sort", "-changed"));

        var context = CreateInvocationContext(server.Urls[0], FixtureApiServer.ValidApiKey);
        var actions = new NodeActions(context, new FileManager(TestRoot, 11, nameof(NodeSearchTests)));

        var result = await actions.SearchNodes(new NodeSearchRequest
        {
            UpdatedOnOrAfter = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc),
            Published = true
        });

        CollectionAssert.AreEquivalent(new[] { "42", "43" }, result.Nodes.Select(node => node.NodeId).ToArray());
        Assert.AreEqual(4, server.LogEntries.Count());

        void Map(string path, string json, Func<IRequestBuilder, IRequestBuilder>? filter = null)
        {
            var request = Request.Create().WithPath(path).UsingGet();
            server.Given(filter?.Invoke(request) ?? request).RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/vnd.api+json")
                .WithBody(json));
        }
    }
}
