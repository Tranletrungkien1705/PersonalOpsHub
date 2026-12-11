using PersonalOpsHub.Models;

namespace PersonalOpsHub.Interfaces;

/// <summary>Kiểm tra an toàn URL chống SSRF cho webhook/http custom jobs và SMTP host.</summary>
public interface IUrlSafetyValidator
{
    /// <summary>Xác thực URL chỉ dùng HTTP/HTTPS công cộng và không trỏ vào mạng nội bộ/metadata.</summary>
    Task<(bool IsSafe, string? Reason)> ValidatePublicHttpUrlAsync(string? rawUrl, CancellationToken ct = default);

    /// <summary>Xác thực hostname hoặc IP công cộng (dùng cho SMTP host và kiểm tra đích kết nối).</summary>
    Task<(bool IsSafe, string? Reason)> ValidatePublicHostAsync(string? rawHost, CancellationToken ct = default);
}

/// <summary>Dịch vụ tính toán lợi nhuận ròng SKU và đơn hàng TMĐT.</summary>
public interface IProfitCalculatorService
{
    /// <summary>Tính toán lãi ròng và biên lợi nhuận cho một SKU.</summary>
    ProfitCalculationResult CalculateProductMargin(decimal costPrice, decimal salePrice, decimal platformFeePercent, decimal shippingFee, decimal adsCostPerUnit);

    /// <summary>Đồng bộ các trường tính toán trực tiếp lên thực thể sản phẩm.</summary>
    void ApplyProductCalculations(EcommerceProduct product);

    /// <summary>Tính toán chi phí và lãi ròng cho đơn hàng dựa trên cấu hình SKU.</summary>
    void ApplyOrderFinancials(EcommerceOrder order, EcommerceProduct product);
}

/// <summary>Trạng thái nhà cung cấp Email (không bao giờ lộ API key).</summary>
public sealed record EmailProviderStatusDto(
    bool BrevoConfigured,
    string SenderEmail,
    string SenderName,
    string Transport);

/// <summary>Dịch vụ chạy chiến dịch Email (Dry-Run hoặc Brevo/Resend/SMTP thực tế).</summary>
public interface IEmailCampaignService
{
    /// <summary>Thực thi chiến dịch Email và ghi nhật ký EmailDeliveryLog.</summary>
    Task<(int Processed, string Summary, string Status)> ExecuteCampaignAsync(RunEmailCampaignRequest request, CancellationToken ct = default);

    /// <summary>Trả về trạng thái cấu hình Brevo HTTPS API từ biến môi trường (ẩn hoàn toàn khóa bí mật).</summary>
    EmailProviderStatusDto GetProviderStatus();
}

/// <summary>Dịch vụ thực thi các ScheduledJob theo loại JobType.</summary>
public interface IJobRunnerService
{
    /// <summary>Chạy một Job theo Id và ghi JobExecutionLog.</summary>
    Task<JobExecutionLog> RunJobAsync(int jobId, string trigger = "Thủ công", CancellationToken ct = default);

    /// <summary>Quét nhanh việc làm Part-time từ Remotive + Arbeitnow + Fallback.</summary>
    Task<(int AddedCount, int TotalScanned, string SourceSummary, List<PartTimeJobLead> NewLeads)> ScanPartTimeLeadsAsync(string keywords, CancellationToken ct = default);
}

/// <summary>Dịch vụ thực thi luồng tự động hóa TMĐT theo từng bước tuần tự.</summary>
public interface IWorkflowEngineService
{
    /// <summary>Thực thi một EcommerceWorkflow và lưu WorkflowRunLog cùng các tác động nghiệp vụ.</summary>
    Task<WorkflowRunLog> ExecuteWorkflowAsync(int workflowId, string trigger = "Thủ công", CancellationToken ct = default);
}

/// <summary>Dịch vụ tính toán Unit Economics TQ-VN (Landed Cost, lãi ròng, hệ số giá và kết luận) cho nguồn hàng 1688/TikTok.</summary>
public interface ISourcingCalculatorService
{
    /// <summary>Chuẩn hóa tham số tính toán trong giới hạn an toàn.</summary>
    SourcingEvalOptions NormalizeOptions(decimal? cnyRate, string? mode, string? channel, decimal? returnRatePct);

    /// <summary>Tính toán đầy đủ chỉ số giá vốn và biên lãi cho một hồ sơ nguồn hàng.</summary>
    SupplierOfferEvaluatedDto Evaluate(SupplierOffer offer, SourcingEvalOptions options);
}
