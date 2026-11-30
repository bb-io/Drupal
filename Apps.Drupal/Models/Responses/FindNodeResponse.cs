using Apps.Drupal.Models.Dtos;

namespace Apps.Drupal.Models.Responses;

public class FindNodeResponse
{
    public bool Found { get; set; }
    public JsonApiNode? Node { get; set; }
}
