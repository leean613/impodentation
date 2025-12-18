namespace Api.Dtos;

public record CreateOrderDto(string CustomerId, string ProductId, int Quantity);
