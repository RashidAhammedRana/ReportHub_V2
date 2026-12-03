
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ReportHub_V2.Data;
using ReportHub_V2.Models;

namespace ReportHub_V2.Controllers
{
    public class FinishFabricReceiveReturnController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<FinishFabricReceiveReturnController> _logger;

        public FinishFabricReceiveReturnController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            ILogger<FinishFabricReceiveReturnController> logger)
        {
            _context = context;
            _userManager = userManager;
            _logger = logger;
        }

        // ==========================================
        // DTO CLASSES
        // ==========================================

        public class BatchDto
        {
            public string? BATCH_NO { get; set; }
        }

        public class AvailableRollDto
        {
            public string? BATCH_NO { get; set; }
            public string? COMPANY_NAME { get; set; }
            public string? STORE_NAME { get; set; }
            public int? PROD_ID { get; set; }
            public string? ITEM_DESCRIPTION { get; set; }
            public int? BARCODE_NO { get; set; }
            public double? AVAILABLE_QNTY { get; set; }
        }


        // ==========================================
        // LOAD BATCH LIST
        // ==========================================

        private async Task LoadBatchNo()
        {
            var batchList = await _context.Database
                .SqlQueryRaw<BatchDto>(
                    "EXEC dbo.SP_GET_BATCH_NO")
                .ToListAsync();

            ViewBag.BatchList = batchList
                .Where(x => !string.IsNullOrWhiteSpace(x.BATCH_NO))
                .Select(x => new SelectListItem
                {
                    Value = x.BATCH_NO,
                    Text = x.BATCH_NO
                })
                .ToList();
        }


        // ==========================================
        // GET: CREATE
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadBatchNo();

            return View(new TblFinFabRcvRtn());
        }


        // ==========================================
        // GET: AVAILABLE ROLLS
        // SP: GET_AVAILABLE_ROLLS
        // PARAMETER: BATCH NO ONLY
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> GetAvailableRolls(string batchNo)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(batchNo))
                    return BadRequest("Batch No is required.");

                var data = await _context.Database
                    .SqlQueryRaw<AvailableRollDto>(
                        "EXEC dbo.GET_AVAILABLE_ROLLS @p_batch_no = {0}",
                        batchNo)
                    .ToListAsync();

                return Json(data);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error loading available rolls for Batch: {BatchNo}",
                    batchNo);

                return StatusCode(500, new
                {
                    message = "Unable to load available rolls."
                });
            }
        }


        // ==========================================
        // POST: CREATE
        // ==========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            TblFinFabRcvRtn finFabRcvRtn)
        {
            try
            {
                // Validate Store and Batch

                if (string.IsNullOrWhiteSpace(finFabRcvRtn.StoreName))
                {
                    ModelState.AddModelError(
                        "StoreName",
                        "Please select Store Name.");
                }

                if (string.IsNullOrWhiteSpace(finFabRcvRtn.BatchNo))
                {
                    ModelState.AddModelError(
                        "BatchNo",
                        "Please select Batch No.");
                }

                if (!finFabRcvRtn.BarcodeNo.HasValue)
                {
                    ModelState.AddModelError(
                        "BarcodeNo",
                        "Please select an available roll.");
                }

                if (!ModelState.IsValid)
                {
                    await LoadBatchNo();
                    return View(finFabRcvRtn);
                }


                // ==================================
                // VERIFY SELECTED ROLL
                // ==================================

                var availableRolls = await _context.Database
                    .SqlQueryRaw<AvailableRollDto>(
                        "EXEC dbo.GET_AVAILABLE_ROLLS @p_batch_no = {0}",
                        finFabRcvRtn.BatchNo)
                    .ToListAsync();


                // Match Batch + Store + Barcode

                var selectedRoll = availableRolls.FirstOrDefault(x =>

                    x.BATCH_NO == finFabRcvRtn.BatchNo &&

                    string.Equals(
                        x.STORE_NAME?.Trim(),
                        finFabRcvRtn.StoreName?.Trim(),
                        StringComparison.OrdinalIgnoreCase) &&

                    x.BARCODE_NO == finFabRcvRtn.BarcodeNo

                );


                if (selectedRoll == null)
                {
                    ModelState.AddModelError(
                        "",
                        "Selected roll is not available for this Store and Batch.");

                    await LoadBatchNo();

                    return View(finFabRcvRtn);
                }


                // ==================================
                // ASSIGN VERIFIED DATABASE VALUES
                // ==================================

                finFabRcvRtn.BatchNo = selectedRoll.BATCH_NO;

                finFabRcvRtn.StoreName = selectedRoll.STORE_NAME;

                finFabRcvRtn.CompanyName = selectedRoll.COMPANY_NAME;

                finFabRcvRtn.ProdId = selectedRoll.PROD_ID;

                finFabRcvRtn.ItemDescription =
                    selectedRoll.ITEM_DESCRIPTION;

                finFabRcvRtn.BarcodeNo = selectedRoll.BARCODE_NO;

                finFabRcvRtn.AvailableQnty =
                    selectedRoll.AVAILABLE_QNTY;


                // ==================================
                // AUDIT INFORMATION
                // ==================================

                finFabRcvRtn.CreatedAt = DateTime.Now;

                finFabRcvRtn.CreatedBy = User.Identity?.Name;


                // ==================================
                // SAVE DATABASE
                // ==================================

                _context.TblFinFabRcvRtn.Add(finFabRcvRtn);

                await _context.SaveChangesAsync();


                TempData["SuccessMessage"] =
                    "Fabric Receive Return saved successfully!";


                return RedirectToAction(
                    nameof(FanishFabricReceiveReturnList));
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error saving Fabric Receive Return.");

                ModelState.AddModelError(
                    "",
                    "Unable to save data. Please try again.");

                await LoadBatchNo();

                return View(finFabRcvRtn);
            }
        }


        // ==========================================
        // GET: LIST
        // KEEP YOUR EXISTING LIST IMPLEMENTATION HERE
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> FanishFabricReceiveReturnList(
            int page = 1,
            string searchString = "")
        {
            // Keep your existing:
            // 1. User Permission
            // 2. Menu Permission
            // 3. Search
            // 4. Pagination
            // 5. ViewBag values

            var data = await _context.TblFinFabRcvRtn
                .AsNoTracking()
                .OrderByDescending(x => x.Ffrrid)
                .ToListAsync();

            return View(data);
        }

    }
}
