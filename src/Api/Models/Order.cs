using System.ComponentModel.DataAnnotations;

namespace Api.Models;

public class Order
{
    [Key]
    public Guid Id { get; set; }

    public string CustomerId { get; set; } = default!;

    public string ProductId { get; set; } = default!;

    public int Quantity { get; set; }

    public DateTime CreatedAt { get; set; }

    public uint RowVersion { get; set; }
}
