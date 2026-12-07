
using System.ComponentModel.DataAnnotations;

namespace ReportHub_V2.ViewModels
{
    public class FinishFabricReceiveReturnViewModel
    {
        [Required(ErrorMessage = "Please select Store Name.")]
        public string? StoreName { get; set; }
        public int? Frrid { get; set; }

        [Required(ErrorMessage = "Please select Batch No.")]
        public string? BatchNo { get; set; }

        [Required(ErrorMessage = "Please select at least one Barcode.")]
        public List<string> BarcodeNos { get; set; } = new();

    }
}
