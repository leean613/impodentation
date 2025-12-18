using System.ComponentModel.DataAnnotations;

namespace Api.Models;

public class IdempotencyRecord
{
    [Key]
    public string IdempotencyKey { get; set; } = default!;

    public string RequestHash { get; set; } = default!;

    public int HttpStatus { get; set; }
    public string ResponseBody { get; set; } = default!;

    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    public bool Completed { get; set; }
}
