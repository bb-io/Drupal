using Apps.Drupal.Actions;
using Apps.Drupal.Models.Requests;
using Tests.Drupal.Base;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace Tests.Drupal;

[TestClass]
public class SourceNodeSearchTests : TestBase
{
    [TestMethod]
    public async Task SearchSourceNodes_UpdatedCutoff_SkipsOlderPagesAndContinuesOtherContentTypes()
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
        var actions = new SourceActions(context, new FileManager(TestRoot, 11, nameof(SourceNodeSearchTests)));

        var result = await actions.SearchSourceNodes(new SourceNodeSearchRequest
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
