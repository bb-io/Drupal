using Blackbird.Applications.Sdk.Common;
using Apps.Drupal.Models.Dtos;

namespace Apps.Drupal.Models.Responses;

public class SourceNodeSearchResponse
{
    public List<JsonApiSourceNode> Nodes { get; set; } = [];
    [Display("Total count")] public int TotalCount { get; set; }
}
