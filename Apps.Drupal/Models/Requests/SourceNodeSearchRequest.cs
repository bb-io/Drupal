using Blackbird.Applications.Sdk.Common;

namespace Apps.Drupal.Models.Requests;

public class SourceNodeSearchRequest
{
    [Display("Content type", Description = "Filter by Drupal content type machine name")]
    public string? ContentType { get; set; }
    [Display("Title contains", Description = "Filter titles without regard to case")]
    public string? TitleContains { get; set; }

    [Display("Updated on or after", Description = "Filter by the node's last update date and time (UTC)")]
    public DateTime? UpdatedOnOrAfter { get; set; }

    [Display("Published", Description = "True for published nodes, false for unpublished nodes")]
    public bool? Published { get; set; }
}
