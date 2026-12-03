namespace ReportHub_V2.Models
{
    public class AvailableRollDto
    {
        public string? BATCH_NO { get; set; }
        public string? COMPANY_NAME { get; set; }
        public string? STORE_NAME { get; set; }
        public int? PROD_ID { get; set; }
        public string? ITEM_DESCRIPTION { get; set; }
        public string? BARCODE_NO { get; set; }
        public double? AVAILABLE_QNTY { get; set; }
    }
}