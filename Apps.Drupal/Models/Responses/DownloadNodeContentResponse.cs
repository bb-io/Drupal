using Blackbird.Applications.Sdk.Common.Files;

namespace Apps.Drupal.Models.Responses;

public class DownloadNodeContentResponse
{
    public FileReference Content { get; set; } = new();
}
