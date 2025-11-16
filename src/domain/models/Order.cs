namespace zap_invoice_api.Domain.Models
{
    public class Order
    {
        public int Id { get; set; }
        public int OrderNumber { get; set; }
        public int SupplierCode { get; set; }
        public string? SupplierDescription { get; set; }
        public string? ItemCode { get; set; }
        public string? ItemDescription { get; set; }
        public int RequesterNumber { get; set; }
        public DateTime DeliveryDate { get; set; }
        public string? User { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Status { get; set; }
    }
}