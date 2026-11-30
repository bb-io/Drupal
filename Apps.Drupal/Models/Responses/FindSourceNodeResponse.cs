using Apps.Drupal.Models.Dtos;

namespace Apps.Drupal.Models.Responses;

public class FindSourceNodeResponse
{
    public bool Found { get; set; }
    public JsonApiSourceNode? Node { get; set; }
}
