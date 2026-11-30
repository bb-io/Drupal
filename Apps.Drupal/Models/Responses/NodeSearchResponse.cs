using Blackbird.Applications.Sdk.Common;
using Apps.Drupal.Models.Dtos;

namespace Apps.Drupal.Models.Responses;

public class NodeSearchResponse
{
    public List<JsonApiNode> Nodes { get; set; } = [];
    [Display("Total count")] public int TotalCount { get; set; }
}
