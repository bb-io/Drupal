using Blackbird.Applications.Sdk.Common;

namespace Apps.Drupal.Models.Requests;

public class FindSourceNodeRequest
{
    [Display("Title", Description = "Exact title, ignoring case")]
    public string Title { get; set; } = string.Empty;
    [Display("Content type", Description = "Drupal content type machine name")]
    public string? ContentType { get; set; }

    [Display("Updated on or after", Description = "Filter by the node's last update date and time (UTC)")]
    public DateTime? UpdatedOnOrAfter { get; set; }

    [Display("Published", Description = "True for published nodes, false for unpublished nodes")]
    public bool? Published { get; set; }
}
