
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ReportHub_V2.Data;
using ReportHub_V2.Models;
using ReportHub_V2.ViewModels;

namespace ReportHub_V2.Controllers
{
    public class ReprocessFabricReceiveController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<ReprocessFabricReceiveController> _logger;

        public ReprocessFabricReceiveController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            ILogger<ReprocessFabricReceiveController> logger)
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
            public decimal? PROD_ID { get; set; }
            public string? ITEM_DESCRIPTION { get; set; }
            public string? BARCODE_NO { get; set; }
            public string? RR_TYPE { get; set; }
            public double? AVAILABLE_QNTY { get; set; }
        }

        // ==========================================
        // LOAD BATCH DROPDOWN
        // ==========================================
        private async Task LoadBatchNo()
        {
            try
            {
                var batchList = await _context.Database
                    .SqlQueryRaw<BatchDto>(@"
                SELECT DISTINCT BATCH_NO
                FROM TBL_FIN_FAB_RCV_RTN
                WHERE RR_TYPE = 'Return'
                  AND BATCH_NO IS NOT NULL
            ")
                    .ToListAsync();

                var dropdownList = batchList
                    .Where(x => !string.IsNullOrWhiteSpace(x.BATCH_NO))
                    .Select(x => x.BATCH_NO!.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(x => new SelectListItem
                    {
                        Value = x,
                        Text = x
                    })
                    .ToList();

                ViewBag.BatchList = dropdownList;

                _logger.LogInformation(
                    "Batch dropdown loaded successfully. Total: {Count}",
                    dropdownList.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading Batch Number dropdown.");

                ViewBag.BatchList = new List<SelectListItem>();
            }
        }


        // ==========================================
        // GET: AVAILABLE ROLLS
        // ONLY RR_TYPE = 'RECEIVE' WILL BE COUNTED
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> GetAvailableRolls(string batchNo, string storeName)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                if (string.IsNullOrWhiteSpace(batchNo))
                    return BadRequest(new { success = false, message = "Batch No is required." });

                if (string.IsNullOrWhiteSpace(storeName))
                    return BadRequest(new { success = false, message = "Store Name is required." });

                batchNo = batchNo.Trim();
                storeName = storeName.Trim();

                _context.Database.SetCommandTimeout(TimeSpan.FromSeconds(120));

                // ==========================================
                // 1. LOAD ORIGINAL BATCH BARCODE LIST
                // ==========================================

                var data = await _context.Database
                    .SqlQueryRaw<AvailableRollDto>(
                        "EXEC SP_GET_REPROCESS_FABRIC_RECEIVE_LIST @BATCH_NO = {0}",
                        batchNo)
                    .ToListAsync();

                // ==========================================
                // 2. FILTER BY STORE
                // ==========================================

                var storeRows = data
                    .Where(x =>
                        x.STORE_NAME != null &&
                        x.STORE_NAME.Trim().Equals(storeName, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                // ==========================================
                // 3. STORE MISMATCH
                // ==========================================

                if (storeRows.Count == 0)
                {
                    stopwatch.Stop();

                    _logger.LogWarning(
                        "Batch {BatchNo} does not belong to store {StoreName}",
                        batchNo, storeName);

                    return Json(new
                    {
                        success = true,
                        batchNo = batchNo,
                        storeName = storeName,
                        totalRolls = 0,
                        receivedCount = 0,
                        availableCount = 0,
                        allReceived = false,
                        storeMismatch = true,                       // ✅ NEW flag
                        data = new List<AvailableRollDto>(),
                        receivedBarcodes = new List<object>()       // ✅ NEW empty array
                    });
                }

                // ==========================================
                // 4. GET ONLY RECEIVED BARCODES
                // ==========================================

                var receivedBarcodes = await _context.Database
                    .SqlQueryRaw<string>(@"
                SELECT DISTINCT BARCODE_NO AS [Value]
                FROM TBL_FIN_FAB_RCV_RTN
                WHERE BATCH_NO = {0}
                  AND RR_TYPE = 'Receive'
                  AND BARCODE_NO IS NOT NULL
            ", batchNo)
                    .ToListAsync();

                var receivedSet = new HashSet<string>(
                    receivedBarcodes
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Select(x => x.Trim()),
                    StringComparer.OrdinalIgnoreCase);

                // ==========================================
                // 5. ORIGINAL UNIQUE BARCODE LIST (store only)
                // ==========================================

                var originalData = storeRows
                    .Where(x => !string.IsNullOrWhiteSpace(x.BARCODE_NO))
                    .GroupBy(x => x.BARCODE_NO.Trim(), StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .ToList();

                var originalBarcodeSet = new HashSet<string>(
                    originalData.Select(x => x.BARCODE_NO.Trim()),
                    StringComparer.OrdinalIgnoreCase);

                // ==========================================
                // 6. COUNTS
                // ==========================================

                int totalRolls = originalBarcodeSet.Count;
                int receivedCount = originalBarcodeSet.Count(x => receivedSet.Contains(x));

                // ==========================================
                // 7. SPLIT INTO RECEIVED vs AVAILABLE
                // ==========================================

                // Already-received rows (for popup display)
                var receivedRows = originalData
                    .Where(x => receivedSet.Contains(x.BARCODE_NO.Trim()))
                    .Select(x => new
                    {
                        barcodeNo = x.BARCODE_NO,
                        batchNo = x.BATCH_NO,
                        companyName = x.COMPANY_NAME,
                        qty = x.AVAILABLE_QNTY,
                        itemDesc = x.ITEM_DESCRIPTION
                    })
                    .ToList();

                // Remaining (un-received) rows — for roll table
                var filteredData = originalData
                    .Where(x => !receivedSet.Contains(x.BARCODE_NO.Trim()))
                    .ToList();

                int availableCount = filteredData.Count;
                bool allReceived = totalRolls > 0 && receivedCount == totalRolls;

                stopwatch.Stop();

                _logger.LogInformation(
                    "Batch: {BatchNo}, Store: {StoreName}, Total: {Total}, Received: {Received}, Remaining: {Remaining}, Time: {Elapsed}ms",
                    batchNo, storeName, totalRolls, receivedCount, availableCount,
                    stopwatch.ElapsedMilliseconds);

                // ==========================================
                // 8. RETURN JSON
                // ==========================================

                return Json(new
                {
                    success = true,
                    batchNo = batchNo,
                    storeName = storeName,
                    totalRolls = totalRolls,
                    receivedCount = receivedCount,
                    availableCount = availableCount,
                    allReceived = allReceived,
                    storeMismatch = false,                       // ✅ NEW flag
                    data = filteredData,                // un-received rolls
                    receivedBarcodes = receivedRows                 // ✅ NEW array
                });
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                _logger.LogError(ex, "Error loading available rolls for Batch: {BatchNo}", batchNo);
                return StatusCode(500, new { success = false, message = "Unable to load available rolls." });
            }
        }



        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadBatchNo();

            return View(new FinishFabricReceiveReturnViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(FinishFabricReceiveReturnViewModel model)
        {
            try
            {
                // 1. VALIDATION
                if (model.BarcodeNos == null ||
                    !model.BarcodeNos.Any())
                {
                    ModelState.AddModelError(
                        nameof(model.BarcodeNos),
                        "Please select at least one Barcode.");
                }

                var selectedBarcodes = (model.BarcodeNos ?? new List<string>())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (selectedBarcodes.Count == 0)
                {
                    ModelState.AddModelError(
                        nameof(model.BarcodeNos),
                        "Please select at least one valid Barcode.");
                }

                if (!ModelState.IsValid)
                {
                    await LoadBatchNo();
                    return View(model);
                }

                string batchNo = model.BatchNo!.Trim();
                string storeName = model.StoreName!.Trim();

                // 2. LOAD AVAILABLE ROLLS

                _context.Database.SetCommandTimeout(
                    TimeSpan.FromSeconds(120));

                var availableRolls = await _context.Database
                    .SqlQueryRaw<AvailableRollDto>(
                        "EXEC SP_GET_REPROCESS_FABRIC_RECEIVE_LIST @BATCH_NO = {0}",batchNo)
                    .ToListAsync();


                // 3. VERIFY SELECTED BARCODES
                var recordsToSave = new List<TblFinFabRcvRtn>();

                var invalidBarcodes = new List<string>();

                foreach (var barcode in selectedBarcodes)
                {
                    var roll = availableRolls.FirstOrDefault(x =>

                        string.Equals(
                            x.BATCH_NO?.Trim(),
                            batchNo,
                            StringComparison.OrdinalIgnoreCase)

                        &&

                        string.Equals(
                            x.STORE_NAME?.Trim(),
                            storeName,
                            StringComparison.OrdinalIgnoreCase)

                        &&

                        string.Equals(
                            x.BARCODE_NO?.Trim(),
                            barcode,
                            StringComparison.OrdinalIgnoreCase)
                    );

                    if (roll == null)
                    {
                        invalidBarcodes.Add(barcode);
                        continue;
                    }

                    // =====================================
                    // 4. CREATE ENTITY RECORD
                    // =====================================

                    recordsToSave.Add(new TblFinFabRcvRtn
                    {
                        BatchNo = roll.BATCH_NO?.Trim(),
                        StoreName = roll.STORE_NAME?.Trim(),
                        CompanyName = roll.COMPANY_NAME,
                        ProdId = roll.PROD_ID,
                        ItemDescription = roll.ITEM_DESCRIPTION,
                        BarcodeNo = roll.BARCODE_NO,
                        AvailableQnty = roll.AVAILABLE_QNTY,
                        RrType = "Receive",
                        CreatedAt = DateTime.Now,
                        CreatedBy = User.Identity?.Name
                    });
                }

                // =====================================
                // 5. CHECK INVALID BARCODE
                // =====================================

                if (invalidBarcodes.Any())
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "Invalid or unavailable Data: " +
                        string.Join(", ", invalidBarcodes));

                    await LoadBatchNo();
                    return View(model);
                }

                // =====================================
                // 6. SAVE MULTIPLE RECORDS
                // =====================================

                await using var transaction =
                    await _context.Database.BeginTransactionAsync();

                await _context.TblFinFabRcvRtn.AddRangeAsync(recordsToSave);

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                // =====================================
                // 7. SUCCESS
                // =====================================

                TempData["SuccessMessage"] =
                    $"{recordsToSave.Count} Data saved successfully!";

                return RedirectToAction(
                    nameof(ReprocessFabricReceiveList));
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error saving multiple Fabric Receive Return records.");

                ModelState.AddModelError(
                    string.Empty,
                    "Unable to save records. Please try again.");

                await LoadBatchNo();

                return View(model);
            }
        }




        [HttpGet]
        public async Task<IActionResult> ReprocessFabricReceiveList(
            int page = 1,
            string searchString = "")
        {
            const int pageSize = 20;

            if (page < 1)
                page = 1;

            var userId = User.FindFirst(
                System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

            // =====================================
            // MENU & PERMISSIONS
            // =====================================

            var menuId = await _context.TblMenu
                .Where(x => x.MenuName == "Reprocess Fabric Receive")
                .Select(x => x.MenuId)
                .FirstOrDefaultAsync();

            var userPermissions = await (
                from up in _context.TblUserPermission
                join pa in _context.TblPermissionAction
                    on up.ActionId equals pa.ActionId
                where up.UserId == userId
                      && up.MenuId == menuId
                      && up.IsAllowed
                select pa.ActionName
            ).ToListAsync();

            ViewBag.CanView = userPermissions.Contains("View");
            ViewBag.CanCreate = userPermissions.Contains("Create");
            ViewBag.CanEdit = userPermissions.Contains("Edit");
            ViewBag.CanDelete = userPermissions.Contains("Delete");

            // =====================================
            // BASE QUERY
            // =====================================

            var query = _context.TblFinFabRcvRtn
                .AsNoTracking()
                .Where(x => x.RrType == "Receive")
                .AsQueryable();

            // =====================================
            // SEARCH
            // =====================================

            if (!string.IsNullOrWhiteSpace(searchString))
            {
                searchString = searchString.Trim();

                query = query.Where(x =>
                    (x.BatchNo != null &&
                     x.BatchNo.Contains(searchString))
                    ||
                    (x.BarcodeNo != null &&
                     x.BarcodeNo.Contains(searchString))
                    ||
                    (x.CompanyName != null &&
                     x.CompanyName.Contains(searchString))
                    ||
                    (x.StoreName != null &&
                     x.StoreName.Contains(searchString))
                    ||
                    (x.ItemDescription != null &&
                     x.ItemDescription.Contains(searchString))
                );
            }

            // =====================================
            // TOTAL RECORDS
            // =====================================

            var totalRecords = await query.CountAsync();

            var totalPages = (int)Math.Ceiling(
                totalRecords / (double)pageSize);

            if (totalPages > 0 && page > totalPages)
                page = totalPages;

            // =====================================
            // PAGINATION
            // =====================================

            var records = await query
                .OrderByDescending(x => x.Ffrrid)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            // =====================================
            // VIEWBAG
            // =====================================

            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = totalPages;
            ViewBag.totalReadings = totalRecords;
            ViewBag.SearchString = searchString;

            return View(records);
        }



        [HttpGet]
        public async Task<IActionResult> Delete(int id, string rrType)
        {
            var data = await _context.TblFinFabRcvRtn
                .FirstOrDefaultAsync(x =>
                    x.Ffrrid == id &&
                    x.RrType == rrType);

            if (data == null)
                return NotFound();

            ViewBag.RrType = rrType;

            return View(data);
        }


        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id, string rrType)
        {
            var data = await _context.TblFinFabRcvRtn
                .FirstOrDefaultAsync(x =>
                    x.Ffrrid == id &&
                    x.RrType == rrType);

            if (data == null)
            {
                TempData["ErrorMessage"] = "Record not found.";
                return RedirectToAction(nameof(ReprocessFabricReceiveList),
                    new { rrType });
            }

            _context.TblFinFabRcvRtn.Remove(data);

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Record deleted successfully.";

            return RedirectToAction(
                nameof(ReprocessFabricReceiveList),
                new { rrType }
            );
        }

    }
}
