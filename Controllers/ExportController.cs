using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalOpsHub.Data;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Xuất báo cáo Excel (.xlsx via ClosedXML) và PDF (.pdf via PdfSharpCore) chuẩn Unicode tiếng Việt cho Nguồn hàng, Sổ cái Lô hàng, Luật 2026 &amp; Jobs.
/// </summary>
[ApiController]
[Route("api/v1/export")]
public class ExportController : ControllerBase
{
    private const string XlsxMimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string PdfMimeType = "application/pdf";
    private const string XmlMimeType = "application/xml";

    private readonly AppDbContext _db;
    private readonly OpsExportService _export;
    private readonly Tt78HiloXmlService _tt78Xml;
    private readonly DatabaseReadyState _readyState;

    public ExportController(
        AppDbContext db,
        OpsExportService export,
        Tt78HiloXmlService tt78Xml,
        DatabaseReadyState readyState)
    {
        _db = db;
        _export = export;
        _tt78Xml = tt78Xml;
        _readyState = readyState;
    }

    [HttpGet("sourcing.xlsx")]
    [AllowAnonymous]
    public async Task<IActionResult> ExportSourcingExcel(
        [FromQuery] decimal? cnyRate = null,
        [FromQuery] string? mode = null,
        [FromQuery] string? channel = null,
        [FromQuery] decimal? returnRatePct = null,
        [FromQuery] string? category = null,
        [FromQuery] string? verdict = null,
        [FromQuery] string? search = null,
        [FromQuery] string? q = null,
        [FromQuery] string? platform = null,
        [FromQuery] string? sort = null,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var searchTerm = string.IsNullOrWhiteSpace(search) ? q : search;
        var bytes = await _export.ExportSourcingWorkbookAsync(
            cnyRate, mode, channel, returnRatePct, category, verdict, searchTerm, platform, sort, ct);

        var fileName = $"PersonalOps_NguonHang1688_{DateTime.UtcNow.AddHours(7):yyyyMMdd_HHmm}.xlsx";
        return File(bytes, XlsxMimeType, fileName);
    }

    [HttpGet("sku/{id:int}/report.pdf")]
    [AllowAnonymous]
    public async Task<IActionResult> ExportSkuReportPdf(
        int id,
        [FromQuery] decimal? cnyRate = null,
        [FromQuery] string? mode = null,
        [FromQuery] string? channel = null,
        [FromQuery] decimal? returnRatePct = null,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var bytes = await _export.ExportSkuReportPdfAsync(id, cnyRate, mode, channel, returnRatePct, ct);
        if (bytes == null)
        {
            return NotFound(new { message = $"Không tìm thấy hồ sơ SKU #{id}." });
        }

        var fileName = $"PersonalOps_SKU_{id}_360_{DateTime.UtcNow.AddHours(7):yyyyMMdd}.pdf";
        return File(bytes, PdfMimeType, fileName);
    }

    [HttpGet("ledger.xlsx")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ExportLedgerExcel(
        [FromQuery] int? stage = null,
        [FromQuery] string? taxEntity = null,
        [FromQuery] string? q = null,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var bytes = await _export.ExportLedgerWorkbookAsync(stage, taxEntity, q, ct);
        var fileName = $"PersonalOps_SoCaiLoHang_{DateTime.UtcNow.AddHours(7):yyyyMMdd_HHmm}.xlsx";
        return File(bytes, XlsxMimeType, fileName);
    }

    [HttpGet("batches/{id:int}/pnl.pdf")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ExportBatchPnlPdf(int id, CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var bytes = await _export.ExportBatchPnlPdfAsync(id, ct);
        if (bytes == null)
        {
            return NotFound(new { message = $"Không tìm thấy lô hàng #{id}." });
        }

        var fileName = $"PersonalOps_QuyetToanLo_{id}_{DateTime.UtcNow.AddHours(7):yyyyMMdd}.pdf";
        return File(bytes, PdfMimeType, fileName);
    }

    [HttpGet("batches/{id:int}/tt78-hilo.xml")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ExportBatchTt78HiloXml(int id, CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var result = await _tt78Xml.BuildForBatchAsync(_db, id, ct);
        if (result == null)
        {
            return NotFound(new { message = $"Không tìm thấy lô hàng #{id}." });
        }

        var fileName = $"PersonalOps_TT78_Hilo_{result.DocumentCode}.xml";
        return File(Encoding.UTF8.GetBytes(result.Xml), XmlMimeType, fileName);
    }

    [HttpGet("batches/{id:int}/tt78-hilo-preview")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> PreviewBatchTt78Hilo(int id, CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var result = await _tt78Xml.BuildForBatchAsync(_db, id, ct);
        if (result == null)
        {
            return NotFound(new { message = $"Không tìm thấy lô hàng #{id}." });
        }

        return Ok(result);
    }

    [HttpGet("playbooks-law.pdf")]
    [AllowAnonymous]
    public IActionResult ExportPlaybooksLawPdf()
    {
        var bytes = _export.ExportPlaybooksLawPdf();
        var fileName = $"PersonalOps_SoTay_12Playbook_Luat2026_{DateTime.UtcNow.AddHours(7):yyyyMMdd}.pdf";
        return File(bytes, PdfMimeType, fileName);
    }

    [HttpGet("jobs.xlsx")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ExportJobsExcel(CancellationToken ct = default)
    {
        var bytes = await _export.ExportJobsWorkbookAsync(ct);
        var fileName = $"PersonalOps_ScheduledJobs_{DateTime.UtcNow.AddHours(7):yyyyMMdd_HHmm}.xlsx";
        return File(bytes, XlsxMimeType, fileName);
    }

    [HttpGet("jobs.pdf")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ExportJobsPdf(CancellationToken ct = default)
    {
        var bytes = await _export.ExportJobsPdfAsync(ct);
        var fileName = $"PersonalOps_ScheduledJobs_{DateTime.UtcNow.AddHours(7):yyyyMMdd}.pdf";
        return File(bytes, PdfMimeType, fileName);
    }

    [HttpGet("cashflow-bi.xlsx")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ExportCashflowBiExcel(CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var bytes = await _export.ExportCashflowBiWorkbookAsync(ct);
        var fileName = $"PersonalOps_Cashflow_Runway_BI_{DateTime.UtcNow.AddHours(7):yyyyMMdd_HHmm}.xlsx";
        return File(bytes, XlsxMimeType, fileName);
    }

    [HttpGet("cashflow-bi.pdf")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ExportCashflowBiPdf(CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var bytes = await _export.ExportCashflowBiPdfAsync(ct);
        var fileName = $"PersonalOps_Cashflow_Runway_BI_{DateTime.UtcNow.AddHours(7):yyyyMMdd}.pdf";
        return File(bytes, PdfMimeType, fileName);
    }

    [HttpPost("table.xlsx")]
    [AllowAnonymous]
    public IActionResult ExportTableExcel([FromBody] OpsExportTableRequest req)
    {
        if (req.Columns is null || req.Columns.Count == 0)
            return BadRequest(new { message = "Cần danh sách Columns." });
        var bytes = _export.BuildTableWorkbook(req);
        var fileName = SanitizeDownloadName(req.FileName, $"PersonalOps_DuLieu_{DateTime.UtcNow.AddHours(7):yyyyMMdd}.xlsx");
        return File(bytes, XlsxMimeType, fileName);
    }

    [HttpPost("table.pdf")]
    [AllowAnonymous]
    public IActionResult ExportTablePdf([FromBody] OpsExportTableRequest req)
    {
        if (req.Columns is null || req.Columns.Count == 0)
            return BadRequest(new { message = "Cần danh sách Columns." });
        var bytes = _export.BuildTablePdf(req);
        var fileName = SanitizeDownloadName(req.FileName, $"PersonalOps_BaoCao_{DateTime.UtcNow.AddHours(7):yyyyMMdd}.pdf");
        return File(bytes, PdfMimeType, fileName);
    }

    private static string SanitizeDownloadName(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var clean = new string(raw.Trim().Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.' ? ch : '-').ToArray());
        return string.IsNullOrWhiteSpace(clean) ? fallback : clean;
    }
}
