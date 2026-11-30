using Blackbird.Applications.Sdk.Common;

namespace Apps.Drupal.Models.Dtos;

public class JsonApiSourceNode
{
    [Display("Node ID")] public string NodeId { get; set; } = string.Empty;
    [Display("Node UUID")] public string Uuid { get; set; } = string.Empty;
    public string? Title { get; set; }
    [Display("Content type")] public string ContentType { get; set; } = string.Empty;
    [Display("Language")] public string? SourceLanguage { get; set; }
    public bool? Published { get; set; }
    [Display("Creation date")] public DateTime? CreationDate { get; set; }
    [Display("Last modified date")] public DateTime? LastModifiedDate { get; set; }
}
