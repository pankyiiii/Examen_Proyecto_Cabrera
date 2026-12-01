namespace NorthWind.Sales.Backend.Repositories.Odoo.Dtos;

public class OdooCustomerDto
{
    public string Id { get; set; } = string.Empty;
    public string Cedula { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? PostalCode { get; set; }
    public decimal CurrentBalance { get; set; } = 0m;
    public bool HasImage { get; set; }
    public string? ProfilePictureContentType { get; set; }
    // resumen de cambio: estado de bloqueo del cliente traido desde odoo
    public bool BloqueadoCompra { get; set; } = false;
}

