using System.Net;
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text.Json;
using Apps.Drupal.Api;
using Apps.Drupal.Constants;
using Apps.Drupal.Invocables;
using Apps.Drupal.Models.Dtos;
using Apps.Drupal.Models.Identifiers;
using Apps.Drupal.Models.Requests;
using Apps.Drupal.Models.Responses;
using Blackbird.Applications.Sdk.Common;
using Blackbird.Applications.Sdk.Common.Actions;
using Blackbird.Applications.Sdk.Common.Exceptions;
using Blackbird.Applications.Sdk.Common.Invocation;
using Blackbird.Applications.SDK.Extensions.FileManagement.Interfaces;
using Blackbird.Applications.Sdk.Utils.Extensions.Sdk;
using Blackbird.Filters.Constants;
using Blackbird.Filters.Enums;
using Blackbird.Filters.Shared;
using Blackbird.Filters.Transformations;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RestSharp;

namespace Apps.Drupal.Actions;

[ActionList("Sources (Beta)")]
public class SourceActions(InvocationContext invocationContext, IFileManagementClient fileManagementClient)
    : AppInvocable(invocationContext)
{
    private const string SourceEndpoint = "/api/tmgmt/blackbird/source";

    [Action("Search source nodes", Description = "Search accessible Drupal nodes using JSON:API")]
    public async Task<SourceNodeSearchResponse> SearchSourceNodes([ActionParameter] SourceNodeSearchRequest input)
    {
        var updatedOnOrAfter = input.UpdatedOnOrAfter is { Kind: DateTimeKind.Local } localDate
            ? localDate.ToUniversalTime()
            : input.UpdatedOnOrAfter;

        var baseUri = new Uri(Creds.Get(CredsNames.BaseUrl).Value.TrimEnd('/') + "/");
        var rootRequest = new ApiRequest("/jsonapi", Method.Get, Creds).AddHeader("Accept", "application/vnd.api+json");
        RestResponse root;
        try { root = await Client.ExecuteWithErrorHandling(rootRequest); }
        catch (PluginApplicationException ex) when (ex.Message.StartsWith("Status code: 404", StringComparison.Ordinal))
        { throw new PluginApplicationException("Drupal JSON:API is unavailable. Enable the JSON:API module."); }

        JObject index;
        try { index = JObject.Parse(root.Content ?? ""); }
        catch (Newtonsoft.Json.JsonException) { throw new PluginApplicationException("Drupal JSON:API returned an invalid response."); }
        if (index["links"] is not JObject links || index["jsonapi"] is not JObject)
            throw new PluginApplicationException("Drupal JSON:API is unavailable or returned an invalid response.");

        var result = new List<JsonApiSourceNode>();
        foreach (var link in links.Properties().Where(x => x.Name.StartsWith("node--", StringComparison.Ordinal)))
        {
            var type = link.Name[6..];
            if (!string.IsNullOrWhiteSpace(input.ContentType) && !string.Equals(type, input.ContentType.Trim(), StringComparison.OrdinalIgnoreCase))
                continue;
            var next = Link(link.Value) ?? throw new PluginApplicationException("Drupal JSON:API returned an invalid collection link.");
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (next != null)
            {
                if (!Uri.TryCreate(baseUri, next, out var uri))
                    throw new PluginApplicationException("Drupal JSON:API returned an invalid collection link.");
                if (uri.Scheme != baseUri.Scheme || uri.Host != baseUri.Host || uri.Port != baseUri.Port || !visited.Add(uri.AbsoluteUri))
                    throw new PluginApplicationException("Drupal JSON:API returned an invalid collection link.");
                var request = new ApiRequest(uri.AbsoluteUri, Method.Get, Creds).AddHeader("Accept", "application/vnd.api+json");
                if (updatedOnOrAfter.HasValue && visited.Count == 1)
                    request.AddQueryParameter("sort", "-changed");

                var response = await Client.ExecuteWithErrorHandling(request);
                JObject page;
                try { page = JObject.Parse(response.Content ?? ""); }
                catch (Newtonsoft.Json.JsonException) { throw new PluginApplicationException("Drupal JSON:API returned an invalid response."); }
                if (page["data"] is not JArray data)
                    throw new PluginApplicationException("Drupal JSON:API returned an invalid node collection.");

                var reachedCutoff = false;
                foreach (var item in data)
                {
                    var attributes = item["attributes"];
                    var modified = attributes?["changed"]?.Value<DateTime?>();
                    if (updatedOnOrAfter is DateTime cutoff)
                    {
                        if (modified is not DateTime modifiedDate)
                            continue;
                        if ((modifiedDate.Kind == DateTimeKind.Local ? modifiedDate.ToUniversalTime() : modifiedDate) < cutoff)
                        {
                            reachedCutoff = true;
                            break;
                        }
                    }

                    var id = attributes?["drupal_internal__nid"]?.ToString();
                    if (string.IsNullOrEmpty(id))
                        throw new PluginApplicationException("Drupal JSON:API did not return a numeric node ID.");
                    var node = new JsonApiSourceNode
                    {
                        NodeId = id, Uuid = item["id"]?.ToString() ?? "", ContentType = type,
                        Title = attributes?["title"]?.ToString(), SourceLanguage = attributes?["langcode"]?.ToString(),
                        Published = attributes?["status"]?.Value<bool?>(),
                        CreationDate = attributes?["created"]?.Value<DateTime?>(), LastModifiedDate = modified
                    };
                    if (input.Published is bool published && node.Published != published)
                        continue;
                    if (!string.IsNullOrWhiteSpace(input.TitleContains) &&
                        node.Title?.Contains(input.TitleContains.Trim(), StringComparison.OrdinalIgnoreCase) != true)
                        continue;

                    result.Add(node);
                }
                next = reachedCutoff ? null : Link(page["links"]?["next"]);
            }
        }
        return new SourceNodeSearchResponse { Nodes = result, TotalCount = result.Count };
    }

    [Action("Find source node", Description = "Find an accessible Drupal node by its exact title using JSON:API")]
    public async Task<FindSourceNodeResponse> FindSourceNode([ActionParameter] FindSourceNodeRequest input)
    {
        if (string.IsNullOrWhiteSpace(input.Title))
            throw new PluginMisconfigurationException("Title is required.");

        var search = await SearchSourceNodes(new SourceNodeSearchRequest
        {
            ContentType = input.ContentType,
            UpdatedOnOrAfter = input.UpdatedOnOrAfter,
            Published = input.Published
        });
        var matches = search.Nodes.Where(x => string.Equals(x.Title, input.Title.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count > 1)
            throw new PluginApplicationException("More than one source node has this title. Specify a content type or use Search source nodes.");
        return new FindSourceNodeResponse { Found = matches.Count == 1, Node = matches.FirstOrDefault() };
    }

    private static string? Link(JToken? token) => token?.Type == JTokenType.String ? token.ToString() : token?["href"]?.ToString();

    [Action("Get source node (Beta)", Description = "Get metadata for the default revision of a node by ID")]
    public async Task<SourceNodeResponse> GetSourceNodeAsync([ActionParameter] SourceNodeIdentifier input)
    {
        var nodeId = input.NodeId?.TrimStart('0');

        if (string.IsNullOrEmpty(nodeId) || !nodeId.All(char.IsAsciiDigit))
            throw new PluginMisconfigurationException("A positive numeric node ID is required.");

        var request = new ApiRequest($"{SourceEndpoint}/node/{nodeId}", Method.Get, Creds);

        var node = await Client.ExecuteWithErrorHandling<SourceNodeDto>(request)
            ?? throw new PluginApplicationException("Drupal returned an empty source-node response.");

        return new SourceNodeResponse
        {
            NodeId = node.NodeId,
            Uuid = node.Uuid,
            Title = node.Title,
            ContentType = node.ContentType,
            SourceLanguage = node.SourceLanguage,
            AvailableLanguages = node.AvailableLanguages,
            Published = node.Published,
            AuthorId = node.AuthorId,
            CreationDate = node.CreationDate,
            LastModifiedDate = node.LastModifiedDate,
            RevisionId = node.RevisionId,
            SourceUrl = node.SourceUrl,
            AdminUrl = node.AdminUrl
        };
    }

    [Action("Download source content (Beta)", Description = "Download a node for translation or collect an existing language for translation memory")]
    public async Task<DownloadSourceContentResponse> DownloadSourceContentAsync(
        [ActionParameter] SourceNodeIdentifier identifier,
        [ActionParameter] DownloadSourceContentRequest input)
    {
        var request = new ApiRequest(SourceEndpoint, Method.Get, Creds)
            .AddQueryParameter("id", identifier.NodeId);

        if (!string.IsNullOrWhiteSpace(input.SourceLanguage))
            request.AddQueryParameter("source", input.SourceLanguage);

        if (input.OmitSlug is bool omitSlug)
            request.AddQueryParameter("omit_slug", omitSlug ? "true" : "false");

        var response = await Client.ExecuteWithErrorHandling(request);
        if (response.RawBytes is not { Length: > 0 } html)
            throw new PluginApplicationException("Drupal returned empty source content.");

        var dispositionHeader = response
            .ContentHeaders?
            .FirstOrDefault(header => string.Equals(header.Name, "Content-Disposition", StringComparison.OrdinalIgnoreCase))?
            .Value?
            .ToString();

        var disposition = ContentDispositionHeaderValue.TryParse(dispositionHeader, out var parsed)
            ? parsed
            : null;

        var fileName = disposition?.FileNameStar;

        if (string.IsNullOrWhiteSpace(fileName))
        {
            fileName = disposition?.FileName;
            if (fileName is ['"', .., '"'])
                fileName = fileName[1..^1];
        }

        if (string.IsNullOrWhiteSpace(fileName))
            throw new PluginApplicationException("Drupal returned source content without a valid download filename.");

        using var stream = new MemoryStream(html, writable: false);
        var content = await fileManagementClient.UploadAsync(stream, "text/html", fileName);
        return new DownloadSourceContentResponse { Content = content };
    }

    [Action("Upload source content (Beta)", Description = "Save translated content in the selected target language and return the submitted file with target metadata when available")]
    public async Task<UploadSourceContentResponse> UploadSourceContentAsync(
        [ActionParameter] UploadSourceContentRequest input)
    {
        if (string.IsNullOrWhiteSpace(input.TargetLanguage))
            throw new PluginMisconfigurationException("A target language is required.");

        await using var stream = await fileManagementClient.DownloadAsync(input.Content);

        var loaded = Transformation.Load(stream, input.Content.Name, input.Content.ContentType);
        if (!loaded.Success)
            throw new PluginMisconfigurationException(loaded.Error);

        var transformation = loaded.Value;
        var rendered = transformation.Target();
        if (!rendered.Success)
            throw new PluginMisconfigurationException(rendered.Error);

        var targetHtml = rendered.Value;
        if (targetHtml.OriginalMediaType != MediaTypeNames.Text.Html)
            throw new PluginMisconfigurationException("Expected HTML generated by Blackbird.");

        // Drupal reads the source locale and node identity from the embedded HTML.
        targetHtml.Language = null;
        var request = new ApiRequest(SourceEndpoint, Method.Post, Creds) { AlwaysSingleFileAsContent = true };
        
        request
            .AddQueryParameter("target", input.TargetLanguage)
            .AddFile("content", () => targetHtml.ToStream(MetadataHandling.Exclude), "translation.html", MediaTypeNames.Text.Html);

        if (input.Publish is bool publish)
            request.AddQueryParameter("publish", publish ? "true" : "false");

        var result = await ExecuteSourceUploadAsync(request)
            ?? throw new PluginApplicationException("Drupal returned an empty source upload response.");

        var response = new UploadSourceContentResponse
        {
            SourcePlugin = result.SourcePlugin,
            ItemType = result.ItemType,
            ItemId = result.ItemId,
            SourceLanguage = result.SourceLanguage,
            TargetLanguage = result.TargetLanguage,
            Outcome = result.Outcome,
            RevisionId = result.RevisionId,
            DefaultRevision = result.DefaultRevision,
            SkippedFields = result.SkippedFields,
            Warnings = result.Warnings
        };

        foreach (var warning in response.Warnings)
            InvocationContext.Logger?.LogWarning?.Invoke(warning, []);

        if (result.TargetMetadata is not { } metadata)
            return response;

        transformation.TargetLanguage = response.TargetLanguage;
        transformation.TargetSystemReference = metadata;

        var outputName = "saved-" + Path.GetFileName(input.Content.Name);

        if (loaded.WasBilingual)
        {
            transformation.SourceSystemReference.ContentId ??= metadata.ContentId;
            using var output = transformation.ToStream();
            response.Content = await fileManagementClient.UploadAsync(output, MediaTypes.Xliff2, Path.ChangeExtension(outputName, ".xlf"));
        }
        else
        {
            targetHtml.Language = transformation.TargetLanguage;
            targetHtml.SystemReference = new SystemReference
            {
                ContentId = WebUtility.HtmlEncode(metadata.ContentId),
                ContentName = WebUtility.HtmlEncode(metadata.ContentName ?? string.Empty),
                AdminUrl = WebUtility.HtmlEncode(metadata.AdminUrl ?? string.Empty),
                PublicUrl = WebUtility.HtmlEncode(metadata.PublicUrl ?? string.Empty),
                SystemName = WebUtility.HtmlEncode(metadata.SystemName),
                SystemRef = WebUtility.HtmlEncode(metadata.SystemRef),
            };
            using var output = targetHtml.ToStream();
            response.Content = await fileManagementClient.UploadAsync(output, MediaTypeNames.Text.Html, outputName);
        }

        return response;
    }

    private async Task<UploadSourceContentDto?> ExecuteSourceUploadAsync(RestRequest request)
    {
        try
        {
            var response = await Client.ExecuteWithErrorHandling(request);
            return response.Content is null ? null : JsonConvert.DeserializeObject<UploadSourceContentDto>(response.Content);
        }
        catch (PluginApplicationException error)
        {
            if (error.Message.StartsWith("Status code: 504", StringComparison.Ordinal))
                throw new PluginApplicationException("Status code: 504. Drupal took too long to reply but may have saved your translation.");

            foreach (var (prefix, expectedCode) in new[]
            {
                ("Status code: 400, Error: ", "duplicate_field"),
                ("Status code: 422, Error: ", "no_applicable_fields")
            })
            {
                if (!error.Message.StartsWith(prefix, StringComparison.Ordinal))
                    continue;

                var content = error.Message[prefix.Length..];
                if (string.IsNullOrWhiteSpace(content))
                    continue;

                try
                {
                    using var body = JsonDocument.Parse(content);
                    var uploadError = body.RootElement;
                    if (uploadError.ValueKind != JsonValueKind.Object ||
                        !uploadError.TryGetProperty("code", out var code) || code.ValueKind != JsonValueKind.String ||
                        !code.ValueEquals(expectedCode) ||
                        !uploadError.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.String)
                        continue;

                    if (uploadError.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var warning in warnings.EnumerateArray())
                        {
                            if (warning.ValueKind == JsonValueKind.String && warning.GetString() is { Length: > 0 } text)
                                InvocationContext.Logger?.LogWarning?.Invoke(text, []);
                        }
                    }

                    if (message.GetString() is { } textMessage)
                        throw new PluginApplicationException(prefix + textMessage);
                }
                catch (System.Text.Json.JsonException)
                {
                }
            }

            throw;
        }
    }
}
