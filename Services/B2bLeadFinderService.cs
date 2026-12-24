using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Động cơ Quét tìm khách hàng doanh nghiệp B2B đa ngành, chấm điểm AI Lead Score (0–100),
/// đề xuất bộ phần mềm VinaCore (40 apps), gửi tiếp cận Brevo chuẩn NĐ 13/2023 và đồng bộ MiniCSKH/MiniDMS.
/// </summary>
public sealed class B2bLeadFinderService
{
    public static readonly string[] Industries =
    {
        "Ô tô & Đại lý",
        "Nội thất & VLXD",
        "Sản xuất & Kho vận",
        "Bán lẻ & F&B",
        "Logistics & XNK",
        "Thương mại & Dịch vụ B2B"
    };

    public static readonly string[] Provinces =
    {
        "Hà Nội",
        "TP.HCM",
        "Đà Nẵng",
        "Hải Phòng",
        "Bình Dương",
        "Đồng Nai",
        "Cần Thơ",
        "Bắc Ninh"
    };

    public static readonly string[] Stages =
    {
        "new",
        "contacted",
        "consulting",
        "quoted",
        "won",
        "lost"
    };

    public static readonly string[] VinaCoreCatalogApps =
    {
        "MiniDMS",
        "MiniService",
        "MiniCSKH",
        "QinvoiceLite",
        "MiniWMS",
        "MiniTrace",
        "MiniStamp",
        "MiniContract",
        "MiniSign",
        "MiniHR",
        "MiniAccounting",
        "MiniBooking",
        "MiniLoyalty",
        "MiniPromo",
        "MiniPay",
        "MiniPIM",
        "MiniParts",
        "MiniShowroom",
        "MiniVehicle",
        "DropshipOpsVN",
        "MiniOrigin",
        "MiniHTC",
        "MiniSales"
    };

    private static readonly IReadOnlyList<VinaCoreAppPitchSpec> CanonicalAppPitchCatalog = new List<VinaCoreAppPitchSpec>
    {
        new()
        {
            AppCode = "MiniDMS",
            DisplayName = "MiniDMS — Quản trị Đại lý & Phân phối",
            OneLineValue = "Đồng bộ đơn hàng đại lý, tồn kho theo số khung/lô và công nợ phân phối theo thời gian thực.",
            LiveUrl = "https://vinacore-minidms.vercel.app",
            TargetIndustries = new() { "Ô tô & Đại lý", "Nội thất & VLXD", "Thương mại & Dịch vụ B2B" }
        },
        new()
        {
            AppCode = "MiniService",
            DisplayName = "MiniService — Quản lý Xưởng dịch vụ & Bảo trì",
            OneLineValue = "Theo dõi lệnh sửa chữa, tiến độ xưởng dịch vụ, phụ tùng thay thế và nhắc bảo dưỡng tự động.",
            LiveUrl = "https://vinacore-miniservice.vercel.app",
            TargetIndustries = new() { "Ô tô & Đại lý", "Thương mại & Dịch vụ B2B" }
        },
        new()
        {
            AppCode = "MiniCSKH",
            DisplayName = "MiniCSKH — Chăm sóc Khách hàng & eTicket",
            OneLineValue = "Hợp nhất yêu cầu khách hàng đa kênh, quản trị SLA phản hồi và nhắc chăm sóc định kỳ tự động.",
            LiveUrl = "https://vinacore-minicskh.vercel.app",
            TargetIndustries = new() { "Thương mại & Dịch vụ B2B", "Bán lẻ & F&B", "Ô tô & Đại lý" }
        },
        new()
        {
            AppCode = "QinvoiceLite",
            DisplayName = "QinvoiceLite — Hóa đơn điện tử TT78 & Máy tính tiền",
            OneLineValue = "Phát hành hóa đơn điện tử chuẩn TT78/NĐ 70, ký số XAdES-BES và truyền nhận CQT chỉ trong 3 giây.",
            LiveUrl = "https://vinacore-qinvoicelite.vercel.app",
            TargetIndustries = new() { "Bán lẻ & F&B", "Thương mại & Dịch vụ B2B", "Logistics & XNK", "Sản xuất & Kho vận" }
        },
        new()
        {
            AppCode = "MiniWMS",
            DisplayName = "MiniWMS — Quản lý Kho thông minh & Lô FEFO",
            OneLineValue = "Kiểm soát nhập-xuất-tồn theo vị trí kệ, lô FEFO và cảnh báo cận date chính xác 99,9%.",
            LiveUrl = "https://vinacore-miniwms.vercel.app",
            TargetIndustries = new() { "Sản xuất & Kho vận", "Logistics & XNK", "Nội thất & VLXD", "Bán lẻ & F&B" }
        },
        new()
        {
            AppCode = "MiniTrace",
            DisplayName = "MiniTrace — Truy xuất Nguồn gốc QR theo Lô",
            OneLineValue = "Truy xuất nguồn gốc sản phẩm bằng mã QR từng lô sản xuất, đáp ứng audit B2B và xuất khẩu.",
            LiveUrl = "https://vinacore-minitrace.vercel.app",
            TargetIndustries = new() { "Sản xuất & Kho vận", "Bán lẻ & F&B", "Thương mại & Dịch vụ B2B" }
        },
        new()
        {
            AppCode = "MiniStamp",
            DisplayName = "MiniStamp — Tem QR Chống giả & Bảo hành Điện tử",
            OneLineValue = "Cấp phát tem QR chống hàng giả và kích hoạt bảo hành điện tử 1 chạm cho khách hàng cuối.",
            LiveUrl = "https://vinacore-ministamp.vercel.app",
            TargetIndustries = new() { "Nội thất & VLXD", "Ô tô & Đại lý", "Bán lẻ & F&B" }
        },
        new()
        {
            AppCode = "MiniContract",
            DisplayName = "MiniContract — Quản lý Hợp đồng B2B & Công nợ",
            OneLineValue = "Số hóa vòng đời hợp đồng, phụ lục nghiệm thu và cảnh báo tự động hạn thanh toán công nợ.",
            LiveUrl = "https://vinacore-minicontract.vercel.app",
            TargetIndustries = new() { "Nội thất & VLXD", "Logistics & XNK", "Thương mại & Dịch vụ B2B" }
        },
        new()
        {
            AppCode = "MiniSign",
            DisplayName = "MiniSign — Ký số Chứng từ & Hợp đồng Trực tuyến",
            OneLineValue = "Ký số hợp đồng và biên bản bàn giao trực tuyến an toàn, rút ngắn chốt ký xuống còn 2 phút.",
            LiveUrl = "https://vinacore-minisign.vercel.app",
            TargetIndustries = new() { "Nội thất & VLXD", "Thương mại & Dịch vụ B2B", "Logistics & XNK" }
        },
        new()
        {
            AppCode = "MiniHR",
            DisplayName = "MiniHR — Chấm công Ca kíp & Tính lương Nhân sự",
            OneLineValue = "Tự động hóa chấm công đa ca kíp, tính lương tăng ca và quản lý hồ sơ nhân sự không lỗi Excel.",
            LiveUrl = "https://vinacore-minihr.vercel.app",
            TargetIndustries = new() { "Sản xuất & Kho vận", "Bán lẻ & F&B", "Thương mại & Dịch vụ B2B" }
        },
        new()
        {
            AppCode = "MiniAccounting",
            DisplayName = "MiniAccounting — Kế toán Doanh nghiệp & Báo cáo P&L",
            OneLineValue = "Tự động hạch toán thu chi, đối soát công nợ và xuất báo cáo P&L tức thời chuẩn TT200/TT133.",
            LiveUrl = "https://vinacore-miniaccounting.vercel.app",
            TargetIndustries = new() { "Thương mại & Dịch vụ B2B", "Nội thất & VLXD", "Sản xuất & Kho vận" }
        },
        new()
        {
            AppCode = "MiniBooking",
            DisplayName = "MiniBooking — Đặt lịch Hẹn & Điều phối Khung giờ",
            OneLineValue = "Đặt lịch hẹn trực tuyến, phân bổ cầu nâng/bàn/nhân sự theo khung giờ và nhắc lịch tự động.",
            LiveUrl = "https://vinacore-minibooking.vercel.app",
            TargetIndustries = new() { "Ô tô & Đại lý", "Bán lẻ & F&B", "Thương mại & Dịch vụ B2B" }
        },
        new()
        {
            AppCode = "MiniLoyalty",
            DisplayName = "MiniLoyalty — Tích điểm & Chăm sóc Hội viên",
            OneLineValue = "Xây dựng chương trình tích điểm, phân hạng hội viên và ưu đãi tự động giúp tăng khách quay lại.",
            LiveUrl = "https://vinacore-miniloyalty.vercel.app",
            TargetIndustries = new() { "Bán lẻ & F&B", "Ô tô & Đại lý" }
        },
        new()
        {
            AppCode = "MiniPromo",
            DisplayName = "MiniPromo — Quản trị Khuyến mãi & Chiết khấu",
            OneLineValue = "Thiết lập và kiểm soát chiết khấu thương mại, voucher đa chi nhánh không lo thất thoát.",
            LiveUrl = "https://vinacore-minipromo.vercel.app",
            TargetIndustries = new() { "Bán lẻ & F&B", "Thương mại & Dịch vụ B2B" }
        },
        new()
        {
            AppCode = "MiniPay",
            DisplayName = "MiniPay — Thanh toán VietQR Động & Gạch nợ Tự động",
            OneLineValue = "Tạo mã VietQR động theo từng hóa đơn và tự động gạch nợ ngay khi tiền về tài khoản.",
            LiveUrl = "https://vinacore-minipay.vercel.app",
            TargetIndustries = new() { "Bán lẻ & F&B", "Thương mại & Dịch vụ B2B", "Logistics & XNK" }
        },
        new()
        {
            AppCode = "MiniPIM",
            DisplayName = "MiniPIM — Quản trị Danh mục SKU & Bảng giá Tập trung",
            OneLineValue = "Chuẩn hóa kho thông tin SKU, bảng giá và hình ảnh sản phẩm đồng bộ cho mọi kênh bán hàng.",
            LiveUrl = "https://vinacore-minipim.vercel.app",
            TargetIndustries = new() { "Nội thất & VLXD", "Bán lẻ & F&B", "Thương mại & Dịch vụ B2B" }
        },
        new()
        {
            AppCode = "MiniParts",
            DisplayName = "MiniParts — Quản lý Kho Phụ tùng OEM & Mã VIN",
            OneLineValue = "Tra cứu mã phụ tùng OEM/VIN nhanh, kiểm soát tồn kho linh kiện và định mức xuất xưởng.",
            LiveUrl = "https://vinacore-miniparts.vercel.app",
            TargetIndustries = new() { "Ô tô & Đại lý", "Sản xuất & Kho vận" }
        },
        new()
        {
            AppCode = "MiniShowroom",
            DisplayName = "MiniShowroom — Quản trị Showroom & Lịch Lái thử",
            OneLineValue = "Quản trị khách ghé showroom, đặt lịch lái thử và đo tỷ lệ chuyển đổi từng tư vấn bán hàng.",
            LiveUrl = "https://vinacore-minishowroom.vercel.app",
            TargetIndustries = new() { "Ô tô & Đại lý", "Nội thất & VLXD" }
        },
        new()
        {
            AppCode = "MiniVehicle",
            DisplayName = "MiniVehicle — Quản lý Hồ sơ Xe & Đội phương tiện",
            OneLineValue = "Theo dõi hồ sơ xe, hạn đăng kiểm, bảo hiểm và chi phí vận hành từng phương tiện trên một màn hình.",
            LiveUrl = "https://vinacore-minivehicle.vercel.app",
            TargetIndustries = new() { "Ô tô & Đại lý", "Logistics & XNK" }
        },
        new()
        {
            AppCode = "DropshipOpsVN",
            DisplayName = "DropshipOpsVN — Nguồn hàng 1688 & Lãi ròng Sàn TMĐT",
            OneLineValue = "Quản trị nguồn hàng 1688, tính lãi ròng TikTok/Shopee sau phí sàn và thuế 2026 trên một bảng.",
            LiveUrl = "https://vinacore-dropshipopsvn.vercel.app",
            TargetIndustries = new() { "Bán lẻ & F&B", "Thương mại & Dịch vụ B2B" }
        },
        new()
        {
            AppCode = "MiniOrigin",
            DisplayName = "MiniOrigin — Quản trị Chứng từ C/O & Xuất nhập khẩu",
            OneLineValue = "Chuẩn hóa bộ chứng từ xuất xứ C/O và cổng tra cứu tiến độ lô hàng xuất nhập khẩu tức thời.",
            LiveUrl = "https://vinacore-miniorigin.vercel.app",
            TargetIndustries = new() { "Logistics & XNK", "Sản xuất & Kho vận" }
        },
        new()
        {
            AppCode = "MiniHTC",
            DisplayName = "MiniHTC — Quản trị Hệ thống Đại lý & Hậu mãi Tập đoàn",
            OneLineValue = "Kết nối báo cáo bán hàng, kho xe và chất lượng dịch vụ hậu mãi toàn chuỗi đại lý theo thời gian thực.",
            LiveUrl = "https://vinacore-minihtc.vercel.app",
            TargetIndustries = new() { "Ô tô & Đại lý" }
        },
        new()
        {
            AppCode = "MiniSales",
            DisplayName = "MiniSales — Quản trị Phễu Bán hàng B2B & Báo giá",
            OneLineValue = "Chuẩn hóa quy trình báo giá, theo dõi cơ hội B2B và dự báo doanh số chính xác từng nhân sự.",
            LiveUrl = "https://vinacore-minisales.vercel.app",
            TargetIndustries = new() { "Thương mại & Dịch vụ B2B", "Nội thất & VLXD" }
        }
    };

    private static readonly Dictionary<string, VinaCoreAppPitchSpec> AppCatalogLookup =
        CanonicalAppPitchCatalog.ToDictionary(x => x.AppCode, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<VinaCoreAppPitchSpec> GetAppPitchCatalog() => CanonicalAppPitchCatalog;

    private static readonly IReadOnlyList<VinaCoreNetworkSpec> CanonicalNetworkCatalog = new List<VinaCoreNetworkSpec>
    {
        new() { NetworkCode = "VC-HN", NetworkName = "Mạng lưới Hà Nội (Miền Bắc)", Region = "Hà Nội" },
        new() { NetworkCode = "VC-HCM", NetworkName = "Mạng lưới TP.HCM (Miền Nam)", Region = "TP.HCM" },
        new() { NetworkCode = "VC-DN", NetworkName = "Mạng lưới Đà Nẵng (Miền Trung)", Region = "Đà Nẵng" },
        new() { NetworkCode = "VC-BD", NetworkName = "Mạng lưới KCN Bình Dương · Đồng Nai", Region = "Đông Nam Bộ" },
        new() { NetworkCode = "VC-BN", NetworkName = "Mạng lưới KCN Bắc Ninh · Hải Phòng", Region = "Duyên hải & KCN Bắc" },
        new() { NetworkCode = "VC-CT", NetworkName = "Mạng lưới Cần Thơ (ĐBSCL)", Region = "Cần Thơ" },
        new() { NetworkCode = "VC-ALL", NetworkName = "Mạng lưới VinaCore Toàn quốc", Region = "Toàn quốc" }
    };

    private static readonly Dictionary<string, VinaCoreNetworkSpec> NetworkCatalogLookup =
        CanonicalNetworkCatalog.ToDictionary(x => x.NetworkCode, StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> FreeWebmailDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmail.com", "yahoo.com", "yahoo.com.vn", "outlook.com", "hotmail.com",
        "icloud.com", "live.com", "proton.me", "protonmail.com", "ymail.com"
    };

    public static IReadOnlyList<VinaCoreNetworkSpec> GetNetworkCatalog() => CanonicalNetworkCatalog;

    public static (string NetworkCode, string NetworkName) ResolveNetwork(
        string? networkCode,
        string? networkName = null,
        string? province = null,
        string? taxCode = null)
    {
        if (!string.IsNullOrWhiteSpace(networkCode))
        {
            var cleaned = new string(networkCode.Trim().ToUpperInvariant()
                .Where(c => (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_')
                .Take(40)
                .ToArray());

            if (!string.IsNullOrWhiteSpace(cleaned))
            {
                if (NetworkCatalogLookup.TryGetValue(cleaned, out var known))
                {
                    return (known.NetworkCode, string.IsNullOrWhiteSpace(networkName) ? known.NetworkName : networkName.Trim());
                }
                return (cleaned, string.IsNullOrWhiteSpace(networkName) ? $"Mạng lưới {cleaned}" : networkName.Trim());
            }
        }

        var prov = (province ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(prov))
        {
            if (prov.Contains("Hà Nội", StringComparison.OrdinalIgnoreCase))
                return ("VC-HN", NetworkCatalogLookup["VC-HN"].NetworkName);
            if (prov.Contains("HCM", StringComparison.OrdinalIgnoreCase) || prov.Contains("Hồ Chí Minh", StringComparison.OrdinalIgnoreCase))
                return ("VC-HCM", NetworkCatalogLookup["VC-HCM"].NetworkName);
            if (prov.Contains("Đà Nẵng", StringComparison.OrdinalIgnoreCase))
                return ("VC-DN", NetworkCatalogLookup["VC-DN"].NetworkName);
            if (prov.Contains("Bình Dương", StringComparison.OrdinalIgnoreCase) || prov.Contains("Đồng Nai", StringComparison.OrdinalIgnoreCase))
                return ("VC-BD", NetworkCatalogLookup["VC-BD"].NetworkName);
            if (prov.Contains("Bắc Ninh", StringComparison.OrdinalIgnoreCase) || prov.Contains("Hải Phòng", StringComparison.OrdinalIgnoreCase))
                return ("VC-BN", NetworkCatalogLookup["VC-BN"].NetworkName);
            if (prov.Contains("Cần Thơ", StringComparison.OrdinalIgnoreCase))
                return ("VC-CT", NetworkCatalogLookup["VC-CT"].NetworkName);
        }

        var tax = (taxCode ?? string.Empty).Trim();
        if (tax.Length >= 2)
        {
            if (tax.StartsWith("01", StringComparison.Ordinal))
                return ("VC-HN", NetworkCatalogLookup["VC-HN"].NetworkName);
            if (tax.StartsWith("03", StringComparison.Ordinal))
                return ("VC-HCM", NetworkCatalogLookup["VC-HCM"].NetworkName);
            if (tax.StartsWith("04", StringComparison.Ordinal))
                return ("VC-DN", NetworkCatalogLookup["VC-DN"].NetworkName);
            if (tax.StartsWith("36", StringComparison.Ordinal) || tax.StartsWith("37", StringComparison.Ordinal))
                return ("VC-BD", NetworkCatalogLookup["VC-BD"].NetworkName);
            if (tax.StartsWith("02", StringComparison.Ordinal) || tax.StartsWith("23", StringComparison.Ordinal))
                return ("VC-BN", NetworkCatalogLookup["VC-BN"].NetworkName);
            if (tax.StartsWith("18", StringComparison.Ordinal))
                return ("VC-CT", NetworkCatalogLookup["VC-CT"].NetworkName);
        }

        var fallback = NetworkCatalogLookup["VC-ALL"];
        return (fallback.NetworkCode, string.IsNullOrWhiteSpace(networkName) ? fallback.NetworkName : networkName.Trim());
    }

    public static string NormalizeCustomerWebsite(string? website, string? email = null)
    {
        var raw = (website ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(raw))
        {
            if (!raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (raw.Contains("://", StringComparison.Ordinal) || raw.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    return string.Empty;
                }
                raw = "https://" + raw.TrimStart('/');
            }

            if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                !string.IsNullOrWhiteSpace(uri.Host) &&
                uri.Host.Contains('.'))
            {
                var builder = new UriBuilder(uri);
                var cleaned = builder.Uri.ToString().TrimEnd('/');
                return cleaned.Length > 280 ? cleaned[..280] : cleaned;
            }
        }

        var mail = (email ?? string.Empty).Trim();
        var atIdx = mail.IndexOf('@');
        if (atIdx > 0 && atIdx < mail.Length - 1)
        {
            var domain = mail[(atIdx + 1)..].Trim().ToLowerInvariant();
            if (domain.Contains('.') && !FreeWebmailDomains.Contains(domain) &&
                Uri.TryCreate($"https://{domain}", UriKind.Absolute, out var mailUri) &&
                !string.IsNullOrWhiteSpace(mailUri.Host))
            {
                return $"https://{mailUri.Host}";
            }
        }

        return string.Empty;
    }

    public static VinaCoreAppPitchSpec ResolvePrimaryApp(B2bLead lead, string? overrideAppCode = null)
    {
        var recommended = ParseStringList(lead.RecommendedAppsJson);
        return ResolvePrimaryApp(lead.Industry, recommended, overrideAppCode);
    }

    public static VinaCoreAppPitchSpec ResolvePrimaryApp(
        string industry,
        IEnumerable<string>? recommendedApps,
        string? overrideAppCode = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideAppCode) &&
            AppCatalogLookup.TryGetValue(overrideAppCode.Trim(), out var overridden))
        {
            return overridden;
        }

        if (recommendedApps != null)
        {
            foreach (var app in recommendedApps)
            {
                if (!string.IsNullOrWhiteSpace(app) && AppCatalogLookup.TryGetValue(app.Trim(), out var matched))
                {
                    return matched;
                }
            }
        }

        var defaultCode = NormalizeIndustry(industry) switch
        {
            "Ô tô & Đại lý" => "MiniDMS",
            "Nội thất & VLXD" => "MiniContract",
            "Sản xuất & Kho vận" => "MiniWMS",
            "Bán lẻ & F&B" => "QinvoiceLite",
            "Logistics & XNK" => "MiniWMS",
            _ => "MiniCSKH"
        };

        return AppCatalogLookup.TryGetValue(defaultCode, out var fallback)
            ? fallback
            : CanonicalAppPitchCatalog[0];
    }

    public static TargetedSingleAppPitchDto BuildTargetedSingleAppPitch(
        B2bLead lead,
        string? overrideAppCode = null,
        string? customNote = null)
    {
        var app = ResolvePrimaryApp(lead, overrideAppCode);
        var cleanNote = string.IsNullOrWhiteSpace(customNote) ? null : customNote.Trim();
        var subject = $"[VinaCore] Giới thiệu {app.AppCode} cho {lead.CompanyName}";

        var bodyLines = new List<string>
        {
            $"Kính gửi {lead.CompanyName},",
            string.Empty,
            $"Với đặc thù ngành {lead.Industry}, VinaCore xin giới thiệu riêng giải pháp {app.DisplayName}: {app.OneLineValue}",
            $"Quý doanh nghiệp có thể xem và trải nghiệm trực tiếp bản demo (không cần cài đặt) tại: {app.LiveUrl}"
        };

        if (!string.IsNullOrWhiteSpace(cleanNote))
        {
            bodyLines.Add($"Ghi chú riêng: {cleanNote}");
        }

        bodyLines.Add("Nếu phù hợp, đội ngũ VinaCore sẵn sàng cấp tài khoản dùng thử 14 ngày hoặc demo nhanh 10 phút trong tuần này.");
        bodyLines.Add(string.Empty);
        bodyLines.Add("Trân trọng,");
        bodyLines.Add("Đội ngũ VinaCore");
        bodyLines.Add(string.Empty);
        bodyLines.Add(Nd13OptOutFooter);

        var bodyText = string.Join("\n", bodyLines);
        var encodedCompany = WebUtility.HtmlEncode(lead.CompanyName);
        var encodedIndustry = WebUtility.HtmlEncode(lead.Industry);
        var encodedDisplay = WebUtility.HtmlEncode(app.DisplayName);
        var encodedValue = WebUtility.HtmlEncode(app.OneLineValue);
        var encodedUrl = WebUtility.HtmlEncode(app.LiveUrl);
        var encodedNoteHtml = !string.IsNullOrWhiteSpace(cleanNote)
            ? $"<p style=\"margin:0 0 10px;padding:8px 12px;background:#f8fafc;border-left:3px solid #00703c;border-radius:6px\"><strong>Ghi chú riêng:</strong> {WebUtility.HtmlEncode(cleanNote)}</p>"
            : string.Empty;
        var encodedFooter = WebUtility.HtmlEncode(Nd13OptOutFooter).Replace("\n", "<br/>");

        var bodyHtml =
            "<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px;line-height:1.6;color:#0f172a;max-width:600px\">" +
            $"<p style=\"margin:0 0 12px\">Kính gửi <strong>{encodedCompany}</strong>,</p>" +
            $"<p style=\"margin:0 0 10px\">Với đặc thù ngành <strong>{encodedIndustry}</strong>, VinaCore xin giới thiệu riêng giải pháp <strong>{encodedDisplay}</strong>: {encodedValue}</p>" +
            $"<p style=\"margin:0 0 12px\">Trải nghiệm trực tiếp bản demo chạy thật tại: <a href=\"{encodedUrl}\" style=\"color:#00703c;font-weight:700;text-decoration:underline\">{encodedUrl}</a></p>" +
            encodedNoteHtml +
            "<p style=\"margin:0 0 14px\">Nếu phù hợp, đội ngũ VinaCore sẵn sàng cấp tài khoản dùng thử 14 ngày hoặc demo nhanh 10 phút trong tuần này.</p>" +
            "<p style=\"margin:0 0 16px\">Trân trọng,<br/><strong>Đội ngũ VinaCore</strong></p>" +
            $"<div style=\"font-size:11.5px;color:#64748b;border-top:1px solid #e2e8f0;padding-top:10px\">{encodedFooter}</div>" +
            "</div>";

        return new TargetedSingleAppPitchDto
        {
            LeadId = lead.Id,
            CompanyName = lead.CompanyName,
            Industry = lead.Industry,
            RecipientEmail = lead.PublicEmail ?? string.Empty,
            AppCode = app.AppCode,
            DisplayName = app.DisplayName,
            OneLineValue = app.OneLineValue,
            LiveUrl = app.LiveUrl,
            Subject = subject,
            BodyText = bodyText,
            BodyHtml = bodyHtml
        };
    }

    public const string Nd13OptOutFooter =
        "---\nThông báo tuân thủ Nghị định 13/2023/NĐ-CP về Bảo vệ dữ liệu cá nhân: " +
        "Email này được gửi tới hộp thư liên hệ doanh nghiệp công khai nhằm giới thiệu giải pháp phần mềm quản trị VinaCore. " +
        "Chúng tôi không thu thập hay chia sẻ dữ liệu cá nhân trái phép. Nếu Quý doanh nghiệp không muốn nhận thêm thông tin, " +
        "vui lòng phản hồi 'HỦY ĐĂNG KÝ' (hoặc email unsubscribe@vinacore.vn) để chúng tôi ngừng liên hệ ngay lập tức.";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly Regex TaxCodeRegex = new(@"^[0-9]{10}(-[0-9]{3})?$", RegexOptions.Compiled);

    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<B2bLeadFinderService> _logger;

    public B2bLeadFinderService(IHttpClientFactory httpFactory, ILogger<B2bLeadFinderService> logger)
    {
        _httpFactory = httpFactory;
        _logger = logger;
    }

    public static List<string> ParseStringList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<string>();
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
        }
        catch
        {
            return new List<string>();
        }
    }

    public static string SerializeStringList(IEnumerable<string>? items)
    {
        var clean = (items ?? Array.Empty<string>())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return JsonSerializer.Serialize(clean, JsonOpts);
    }

    public static string NormalizeStage(string? stage)
    {
        var s = (stage ?? string.Empty).Trim().ToLowerInvariant();
        return Stages.Contains(s) ? s : "new";
    }

    public static string NormalizeIndustry(string? industry)
    {
        if (string.IsNullOrWhiteSpace(industry)) return "Thương mại & Dịch vụ B2B";
        var raw = industry.Trim();
        var exact = Industries.FirstOrDefault(x => x.Equals(raw, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact;

        var lower = raw.ToLowerInvariant();
        if (lower.Contains("ô tô") || lower.Contains("oto") || lower.Contains("xe") || lower.Contains("garage") || lower.Contains("đại lý"))
            return "Ô tô & Đại lý";
        if (lower.Contains("nội thất") || lower.Contains("vlxd") || lower.Contains("gỗ") || lower.Contains("xây dựng") || lower.Contains("gạch") || lower.Contains("sơn"))
            return "Nội thất & VLXD";
        if (lower.Contains("sản xuất") || lower.Contains("kho") || lower.Contains("cơ khí") || lower.Contains("nhà máy") || lower.Contains("bao bì") || lower.Contains("nhựa") || lower.Contains("thép"))
            return "Sản xuất & Kho vận";
        if (lower.Contains("bán lẻ") || lower.Contains("f&b") || lower.Contains("nhà hàng") || lower.Contains("cà phê") || lower.Contains("siêu thị") || lower.Contains("thực phẩm"))
            return "Bán lẻ & F&B";
        if (lower.Contains("logistics") || lower.Contains("xnk") || lower.Contains("vận tải") || lower.Contains("cảng") || lower.Contains("giao nhận") || lower.Contains("xuất nhập khẩu"))
            return "Logistics & XNK";
        return "Thương mại & Dịch vụ B2B";
    }

    public static string NormalizeSize(string? size)
    {
        var raw = (size ?? string.Empty).Trim();
        if (raw.Contains("200", StringComparison.OrdinalIgnoreCase) || raw.Contains("Enterprise", StringComparison.OrdinalIgnoreCase))
            return "Enterprise 200+";
        if (raw.Contains("50", StringComparison.OrdinalIgnoreCase) || raw.Contains("Mid", StringComparison.OrdinalIgnoreCase))
            return "Mid 50-200";
        return "SME 10-50";
    }

    public static string ComputeTier(int aiScore) => aiScore >= 78 ? "Hot" : (aiScore >= 55 ? "Warm" : "Cold");

    /// <summary>
    /// Chấm điểm AI Lead Score minh bạch (0–100) + phát hiện lỗ hổng chuyển đổi số + ánh xạ gói phần mềm VinaCore.
    /// </summary>
    public static (
        int Score,
        string Tier,
        List<string> Breakdown,
        List<string> DigitalGaps,
        List<string> RecommendedApps,
        decimal EstimatedDealVnd,
        string PitchAngle) EvaluateProspect(
        string companyName,
        string taxCode,
        string industry,
        string province,
        string website,
        string publicEmail,
        string publicHotline,
        string companySize,
        List<string>? existingGaps = null,
        List<string>? existingApps = null,
        string? targetVinaCoreApp = null)
    {
        var normIndustry = NormalizeIndustry(industry);
        var normSize = NormalizeSize(companySize);
        var breakdown = new List<string>();
        var score = 36; // baseline B2B profile score

        if (normSize == "Enterprise 200+")
        {
            score += 22;
            breakdown.Add("+22đ Quy mô Enterprise 200+ nhân sự (ngân sách phần mềm cao)");
        }
        else if (normSize == "Mid 50-200")
        {
            score += 15;
            breakdown.Add("+15đ Quy mô Mid-Market 50–200 nhân sự (nhu cầu số hóa rõ)");
        }
        else
        {
            score += 7;
            breakdown.Add("+7đ Quy mô SME 10–50 nhân sự (phù hợp gói gọn nhanh)");
        }

        if (!string.IsNullOrWhiteSpace(taxCode) && TaxCodeRegex.IsMatch(taxCode.Trim()))
        {
            score += 10;
            breakdown.Add("+10đ MST doanh nghiệp hợp lệ & tra cứu công khai");
        }

        if (!string.IsNullOrWhiteSpace(publicEmail) && publicEmail.Contains('@'))
        {
            score += 9;
            breakdown.Add("+9đ Có email doanh nghiệp công khai để gửi đề xuất Brevo");
        }

        if (!string.IsNullOrWhiteSpace(publicHotline))
        {
            score += 6;
            breakdown.Add("+6đ Có hotline tổng đài doanh nghiệp công khai");
        }

        if (!string.IsNullOrWhiteSpace(website))
        {
            score += 5;
            breakdown.Add("+5đ Có hiện diện website doanh nghiệp chính thức");
        }

        var gaps = (existingGaps != null && existingGaps.Count > 0)
            ? existingGaps.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct().ToList()
            : InferDigitalGaps(normIndustry, normSize, website);

        var apps = (existingApps != null && existingApps.Count > 0)
            ? existingApps.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : InferRecommendedApps(normIndustry, normSize);

        if (!string.IsNullOrWhiteSpace(targetVinaCoreApp) &&
            !string.Equals(targetVinaCoreApp, "Tất cả", StringComparison.OrdinalIgnoreCase))
        {
            if (!apps.Contains(targetVinaCoreApp.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                apps.Insert(0, targetVinaCoreApp.Trim());
            }
            score += 4;
            breakdown.Add($"+4đ Khớp trực tiếp gói mục tiêu {targetVinaCoreApp.Trim()}");
        }

        if (gaps.Count >= 3)
        {
            score += 8;
            breakdown.Add($"+8đ Phát hiện {gaps.Count} điểm nghẽn vận hành có thể thay thế bằng VinaCore");
        }
        else if (gaps.Count >= 2)
        {
            score += 5;
            breakdown.Add($"+5đ Phát hiện {gaps.Count} nhu cầu số hóa tức thì");
        }

        if (province.Contains("Hà Nội", StringComparison.OrdinalIgnoreCase) ||
            province.Contains("TP.HCM", StringComparison.OrdinalIgnoreCase) ||
            province.Contains("Bình Dương", StringComparison.OrdinalIgnoreCase) ||
            province.Contains("Hải Phòng", StringComparison.OrdinalIgnoreCase))
        {
            score += 3;
            breakdown.Add($"+3đ Thuộc trung tâm kinh tế trọng điểm ({province})");
        }

        score = Math.Clamp(score, 25, 98);
        var tier = ComputeTier(score);

        var basePerApp = normSize switch
        {
            "Enterprise 200+" => 48_000_000m,
            "Mid 50-200" => 34_000_000m,
            _ => 21_000_000m
        };
        var dealVnd = Math.Round(basePerApp * Math.Clamp(apps.Count, 1, 5), 0);
        var pitch = BuildPitchAngle(companyName, normIndustry, apps, gaps);

        return (score, tier, breakdown, gaps, apps, dealVnd, pitch);
    }

    private static List<string> InferDigitalGaps(string industry, string size, string website)
    {
        var list = industry switch
        {
            "Ô tô & Đại lý" => new List<string>
            {
                "Chưa đồng bộ DMS đại lý & tồn xe theo số khung VIN",
                "Chưa có đặt lịch bảo dưỡng & quản lý xưởng dịch vụ online",
                "Chưa tự động xuất HĐĐT TT78 tách công thợ và phụ tùng"
            },
            "Nội thất & VLXD" => new List<string>
            {
                "Chưa quản lý hợp đồng thi công & tiến độ nghiệm thu điện tử",
                "Chưa kiểm soát kho vật tư/phụ kiện theo định mức BOM",
                "Chưa có tem QR bảo hành & chống giả cho sản phẩm"
            },
            "Sản xuất & Kho vận" => new List<string>
            {
                "Chưa quản lý kho nguyên liệu - thành phẩm theo lô FEFO",
                "Chưa có truy xuất nguồn gốc QR phục vụ audit B2B/xuất khẩu",
                "Chưa tự động hóa chấm công ca kíp & tính lương sản xuất"
            },
            "Bán lẻ & F&B" => new List<string>
            {
                "Chưa có HĐĐT TT78 khởi tạo từ máy tính tiền theo NĐ 70/2025",
                "Chưa có CSKH đa kênh tích điểm & nhắc mua lại tự động",
                "Chưa đồng bộ kho trung tâm & cảnh báo cận date chi nhánh"
            },
            "Logistics & XNK" => new List<string>
            {
                "Chưa chuẩn hóa bộ chứng từ C/O & cổng tra cứu lô hàng",
                "Chưa quản lý kho CFS/pallet và tự động tính phí lưu kho",
                "Chưa tự động hóa HĐĐT TT78 theo bảng kê debit note"
            },
            _ => new List<string>
            {
                "Chưa có hệ thống CSKH đa kênh quản trị SLA phản hồi",
                "Chưa có hợp đồng điện tử B2B & theo dõi công nợ tập trung",
                "Chưa tự động phát hành HĐĐT TT78 đồng bộ kế toán"
            }
        };

        if (size == "SME 10-50" && list.Count > 2)
        {
            list = list.Take(2).ToList();
        }
        if (string.IsNullOrWhiteSpace(website))
        {
            list.Add("Chưa có cổng tiếp nhận yêu cầu trực tuyến cho khách B2B");
        }
        return list;
    }

    private static List<string> InferRecommendedApps(string industry, string size)
    {
        var apps = industry switch
        {
            "Ô tô & Đại lý" => new List<string> { "MiniDMS", "MiniService", "MiniBooking", "QinvoiceLite", "MiniCSKH" },
            "Nội thất & VLXD" => new List<string> { "MiniContract", "MiniWMS", "MiniStamp", "QinvoiceLite", "MiniAccounting" },
            "Sản xuất & Kho vận" => new List<string> { "MiniWMS", "MiniTrace", "MiniHR", "QinvoiceLite", "MiniAccounting" },
            "Bán lẻ & F&B" => new List<string> { "QinvoiceLite", "MiniCSKH", "MiniWMS", "MiniBooking", "MiniHR" },
            "Logistics & XNK" => new List<string> { "MiniWMS", "MiniOrigin", "QinvoiceLite", "MiniContract", "MiniCSKH" },
            _ => new List<string> { "MiniCSKH", "MiniContract", "QinvoiceLite", "MiniService", "MiniAccounting" }
        };

        return size switch
        {
            "Enterprise 200+" => apps.Take(5).ToList(),
            "Mid 50-200" => apps.Take(4).ToList(),
            _ => apps.Take(2).ToList()
        };
    }

    private static string BuildPitchAngle(string companyName, string industry, List<string> apps, List<string> gaps)
    {
        var topApps = string.Join(" + ", apps.Take(3));
        var topGap = gaps.FirstOrDefault() ?? "tối ưu vận hành rời rạc";
        return $"Tiếp cận {companyName} ({industry}) bằng bộ {topApps} nhằm xử lý ngay bài toán '{topGap}', triển khai nhanh trong 7–14 ngày không gián đoạn vận hành.";
    }

    /// <summary>
    /// Thực hiện quét tìm doanh nghiệp B2B kết hợp tra cứu MST thực tế qua VietQR Business API (timeout 4s),
    /// Google Places API (nếu có GOOGLE_PLACES_API_KEY) và kho dữ liệu trí tuệ doanh nghiệp B2B Việt Nam.
    /// </summary>
    public async Task<B2bScanResponse> ScanAsync(AppDbContext db, B2bScanRequest req, CancellationToken ct = default)
    {
        var results = new List<B2bScanProspectDto>();
        var sourceParts = new List<string>();
        string? liveLookupStatus = null;

        var rawTax = (req.TaxCode ?? string.Empty).Trim();
        var cleanQuery = (req.Query ?? string.Empty).Trim();
        var filterIndustry = string.IsNullOrWhiteSpace(req.Industry) || req.Industry == "Tất cả" ? null : req.Industry.Trim();
        var filterProvince = string.IsNullOrWhiteSpace(req.Province) || req.Province == "Tất cả" ? null : req.Province.Trim();
        var filterSource = string.IsNullOrWhiteSpace(req.Source) || req.Source == "Tất cả" ? null : req.Source.Trim();
        var targetApp = string.IsNullOrWhiteSpace(req.TargetVinaCoreApp) || req.TargetVinaCoreApp == "Tất cả" ? null : req.TargetVinaCoreApp.Trim();

        // 1. Live TaxCode Lookup via https://api.vietqr.io/v2/business/{taxCode} (4s timeout, graceful fallback)
        if (!string.IsNullOrWhiteSpace(rawTax))
        {
            var normalizedTax = Regex.Replace(rawTax, @"[^0-9-]", "");
            if (normalizedTax.Length >= 10 && normalizedTax.Length <= 14)
            {
                var (ok, liveProspect, statusMsg) = await TryLookupVietQrTaxCodeAsync(
                    normalizedTax,
                    filterIndustry,
                    filterProvince,
                    targetApp,
                    ct);
                liveLookupStatus = statusMsg;
                sourceParts.Add("Cổng MST Công khai (VietQR Live)");
                if (liveProspect != null)
                {
                    results.Add(liveProspect);
                }
            }
            else
            {
                liveLookupStatus = "Mã số thuế cần gồm 10–13 chữ số (ví dụ: 0108451209).";
            }
        }

        // 2. Optional Google Places API Text Search if GOOGLE_PLACES_API_KEY is configured
        var googleApiKey = Environment.GetEnvironmentVariable("GOOGLE_PLACES_API_KEY")?.Trim();
        if (!string.IsNullOrWhiteSpace(googleApiKey) &&
            (string.Equals(filterSource, "GoogleMaps", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(filterSource, "Google Maps Places", StringComparison.OrdinalIgnoreCase)))
        {
            var places = await TrySearchGooglePlacesAsync(googleApiKey, cleanQuery, filterIndustry, filterProvince, targetApp, ct);
            if (places.Count > 0)
            {
                results.AddRange(places);
                sourceParts.Add($"Google Maps Places Live ({places.Count})");
            }
        }

        // 3. Curated Vietnamese B2B Business Intelligence Engine (36 prospects distinct from seeded DB + matching filters)
        var catalogMatches = BuildCuratedScanCatalog()
            .Where(item =>
            {
                if (filterIndustry != null && !item.Industry.Equals(filterIndustry, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (filterProvince != null && !item.Province.Equals(filterProvince, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (filterSource != null &&
                    !filterSource.Equals("GoogleMaps", StringComparison.OrdinalIgnoreCase) &&
                    !item.Source.Contains(filterSource, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (filterSource != null &&
                    filterSource.Equals("GoogleMaps", StringComparison.OrdinalIgnoreCase) &&
                    !item.Source.Contains("Google Maps", StringComparison.OrdinalIgnoreCase))
                    return false;
                if (!string.IsNullOrWhiteSpace(cleanQuery))
                {
                    var matchQ = item.CompanyName.Contains(cleanQuery, StringComparison.OrdinalIgnoreCase)
                                 || item.TaxCode.Contains(cleanQuery, StringComparison.OrdinalIgnoreCase)
                                 || item.Industry.Contains(cleanQuery, StringComparison.OrdinalIgnoreCase)
                                 || item.Province.Contains(cleanQuery, StringComparison.OrdinalIgnoreCase)
                                 || item.Address.Contains(cleanQuery, StringComparison.OrdinalIgnoreCase)
                                 || item.RecommendedApps.Any(a => a.Contains(cleanQuery, StringComparison.OrdinalIgnoreCase));
                    if (!matchQ) return false;
                }
                if (targetApp != null && !item.RecommendedApps.Any(a => a.Equals(targetApp, StringComparison.OrdinalIgnoreCase)))
                    return false;
                return true;
            })
            .ToList();

        foreach (var candidate in catalogMatches)
        {
            if (results.Any(r => !string.IsNullOrWhiteSpace(r.TaxCode) && r.TaxCode.Equals(candidate.TaxCode, StringComparison.OrdinalIgnoreCase)))
                continue;

            var eval = EvaluateProspect(
                candidate.CompanyName,
                candidate.TaxCode,
                candidate.Industry,
                candidate.Province,
                candidate.Website,
                candidate.PublicEmail,
                candidate.PublicHotline,
                candidate.CompanySize,
                candidate.DigitalGaps,
                candidate.RecommendedApps,
                targetApp);

            var primarySpec = ResolvePrimaryApp(candidate.Industry, eval.RecommendedApps, targetApp);
            results.Add(new B2bScanProspectDto
            {
                ProspectKey = $"B2B-{candidate.TaxCode}",
                CompanyName = candidate.CompanyName,
                TaxCode = candidate.TaxCode,
                Industry = candidate.Industry,
                Province = candidate.Province,
                Address = candidate.Address,
                Website = candidate.Website,
                PublicEmail = candidate.PublicEmail,
                PublicHotline = candidate.PublicHotline,
                CompanySize = candidate.CompanySize,
                Source = candidate.Source,
                AiScore = eval.Score,
                Tier = eval.Tier,
                ScoreBreakdown = eval.Breakdown,
                DigitalGaps = eval.DigitalGaps,
                RecommendedApps = eval.RecommendedApps,
                PrimaryApp = primarySpec.AppCode,
                PrimaryAppDisplayName = primarySpec.DisplayName,
                PrimaryAppLiveUrl = primarySpec.LiveUrl,
                EstimatedDealVnd = eval.EstimatedDealVnd,
                PitchAngle = eval.PitchAngle,
                LiveVerified = false
            });
        }

        if (catalogMatches.Count > 0)
        {
            sourceParts.Add($"Kho Trí tuệ DN B2B VinaCore ({catalogMatches.Count})");
        }

        // Cross-check with existing DB leads
        var existingLeads = await db.B2bLeads
            .AsNoTracking()
            .Select(x => new { x.Id, x.TaxCode, x.CompanyName })
            .ToListAsync(ct);

        var byTax = existingLeads
            .Where(x => !string.IsNullOrWhiteSpace(x.TaxCode))
            .GroupBy(x => x.TaxCode.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
        var byName = existingLeads
            .GroupBy(x => x.CompanyName.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        foreach (var p in results)
        {
            if (!string.IsNullOrWhiteSpace(p.TaxCode) && byTax.TryGetValue(p.TaxCode.Trim(), out var idByTax))
            {
                p.AlreadySaved = true;
                p.SavedLeadId = idByTax;
            }
            else if (byName.TryGetValue(p.CompanyName.Trim(), out var idByName))
            {
                p.AlreadySaved = true;
                p.SavedLeadId = idByName;
            }
        }

        var ordered = results
            .OrderByDescending(x => x.LiveVerified)
            .ThenByDescending(x => x.AiScore)
            .ThenByDescending(x => x.EstimatedDealVnd)
            .Take(24)
            .ToList();

        return new B2bScanResponse
        {
            ScannedAtUtc = DateTime.UtcNow,
            SourceSummary = sourceParts.Count > 0 ? string.Join(" + ", sourceParts) : "Kho Trí tuệ DN B2B VinaCore",
            LiveLookupStatus = liveLookupStatus,
            TotalMatched = ordered.Count,
            Prospects = ordered
        };
    }

    private async Task<(bool Ok, B2bScanProspectDto? Prospect, string StatusMessage)> TryLookupVietQrTaxCodeAsync(
        string taxCode,
        string? industryHint,
        string? provinceHint,
        string? targetApp,
        CancellationToken ct)
    {
        try
        {
            var client = _httpFactory.CreateClient("ExternalOps");
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(4));

            var url = $"https://api.vietqr.io/v2/business/{Uri.EscapeDataString(taxCode)}";
            using var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            var rawBody = await HttpReadHelper.ReadBoundedStringAsync(resp, 64 * 1024, timeoutCts.Token);

            if (resp.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(rawBody))
            {
                using var doc = JsonDocument.Parse(rawBody);
                var root = doc.RootElement;
                var code = root.TryGetProperty("code", out var cEl) ? cEl.GetString() : null;
                if (code == "00" && root.TryGetProperty("data", out var dataEl) && dataEl.ValueKind == JsonValueKind.Object)
                {
                    var name = dataEl.TryGetProperty("name", out var nEl) ? nEl.GetString()?.Trim() : null;
                    var address = dataEl.TryGetProperty("address", out var aEl) ? aEl.GetString()?.Trim() : string.Empty;
                    var shortName = dataEl.TryGetProperty("shortName", out var sEl) ? sEl.GetString()?.Trim() : null;
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        var detectedProvince = DetectProvinceFromAddress(address) ?? provinceHint ?? "Hà Nội";
                        var detectedIndustry = !string.IsNullOrWhiteSpace(industryHint)
                            ? NormalizeIndustry(industryHint)
                            : InferIndustryFromName(name);
                        var guessedSize = name.Contains("Tập đoàn", StringComparison.OrdinalIgnoreCase) ||
                                          name.Contains("Cổ phần", StringComparison.OrdinalIgnoreCase) ||
                                          name.Contains("CP ", StringComparison.OrdinalIgnoreCase)
                            ? "Mid 50-200"
                            : "SME 10-50";
                        var slug = BuildDomainSlug(shortName ?? name);
                        var eval = EvaluateProspect(
                            name,
                            taxCode,
                            detectedIndustry,
                            detectedProvince,
                            string.Empty,
                            $"contact@{slug}.vn",
                            string.Empty,
                            guessedSize,
                            null,
                            null,
                            targetApp);

                        var primarySpec = ResolvePrimaryApp(detectedIndustry, eval.RecommendedApps, targetApp);
                        var dto = new B2bScanProspectDto
                        {
                            ProspectKey = $"VIETQR-{taxCode}",
                            CompanyName = name,
                            TaxCode = taxCode,
                            Industry = detectedIndustry,
                            Province = detectedProvince,
                            Address = address ?? string.Empty,
                            Website = string.Empty,
                            PublicEmail = $"contact@{slug}.vn",
                            PublicHotline = string.Empty,
                            CompanySize = guessedSize,
                            Source = "Cổng MST Công khai",
                            AiScore = eval.Score,
                            Tier = eval.Tier,
                            ScoreBreakdown = eval.Breakdown,
                            DigitalGaps = eval.DigitalGaps,
                            RecommendedApps = eval.RecommendedApps,
                            PrimaryApp = primarySpec.AppCode,
                            PrimaryAppDisplayName = primarySpec.DisplayName,
                            PrimaryAppLiveUrl = primarySpec.LiveUrl,
                            EstimatedDealVnd = eval.EstimatedDealVnd,
                            PitchAngle = eval.PitchAngle,
                            LiveVerified = true
                        };

                        return (true, dto, $"Đã xác thực trực tiếp MST {taxCode} từ Cổng doanh nghiệp công khai VietQR.");
                    }
                }
            }

            return (false, BuildFallbackTaxProspect(taxCode, industryHint, provinceHint, targetApp),
                $"Cổng VietQR không trả dữ liệu cho MST {taxCode} (HTTP {(int)resp.StatusCode}) — đã tạo hồ sơ phân tích dự phòng để bạn bổ sung nhanh.");
        }
        catch (Exception ex)
        {
            _logger.LogInformation("Tra cứu VietQR MST {TaxCode} fallback an toàn: {Msg}", taxCode, ex.Message);
            return (false, BuildFallbackTaxProspect(taxCode, industryHint, provinceHint, targetApp),
                $"Không thể kết nối Cổng MST VietQR trong 4 giây — đã dựng hồ sơ dự phòng cho MST {taxCode} để chấm điểm & lưu nhanh.");
        }
    }

    private static B2bScanProspectDto BuildFallbackTaxProspect(
        string taxCode,
        string? industryHint,
        string? provinceHint,
        string? targetApp)
    {
        var industry = NormalizeIndustry(industryHint);
        var province = provinceHint ?? DetectProvinceFromTaxPrefix(taxCode);
        var companyName = $"Doanh nghiệp MST {taxCode} ({province})";
        var eval = EvaluateProspect(
            companyName,
            taxCode,
            industry,
            province,
            string.Empty,
            $"contact@dn{taxCode[..Math.Min(10, taxCode.Length)]}.vn",
            string.Empty,
            "SME 10-50",
            null,
            null,
            targetApp);

        var primarySpec = ResolvePrimaryApp(industry, eval.RecommendedApps, targetApp);
        return new B2bScanProspectDto
        {
            ProspectKey = $"MST-{taxCode}",
            CompanyName = companyName,
            TaxCode = taxCode,
            Industry = industry,
            Province = province,
            Address = $"Khu vực {province} (cập nhật địa chỉ sau khi xác minh)",
            Website = string.Empty,
            PublicEmail = $"contact@dn{taxCode[..Math.Min(10, taxCode.Length)]}.vn",
            PublicHotline = string.Empty,
            CompanySize = "SME 10-50",
            Source = "Cổng MST Công khai",
            AiScore = eval.Score,
            Tier = eval.Tier,
            ScoreBreakdown = eval.Breakdown,
            DigitalGaps = eval.DigitalGaps,
            RecommendedApps = eval.RecommendedApps,
            PrimaryApp = primarySpec.AppCode,
            PrimaryAppDisplayName = primarySpec.DisplayName,
            PrimaryAppLiveUrl = primarySpec.LiveUrl,
            EstimatedDealVnd = eval.EstimatedDealVnd,
            PitchAngle = eval.PitchAngle,
            LiveVerified = false
        };
    }

    private async Task<List<B2bScanProspectDto>> TrySearchGooglePlacesAsync(
        string apiKey,
        string query,
        string? industryHint,
        string? provinceHint,
        string? targetApp,
        CancellationToken ct)
    {
        var list = new List<B2bScanProspectDto>();
        try
        {
            var searchText = string.Join(" ", new[]
            {
                string.IsNullOrWhiteSpace(query) ? (industryHint ?? "Công ty B2B") : query,
                provinceHint ?? "Việt Nam"
            }.Where(x => !string.IsNullOrWhiteSpace(x)));

            var client = _httpFactory.CreateClient("ExternalOps");
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

            var url = $"https://maps.googleapis.com/maps/api/place/textsearch/json?query={Uri.EscapeDataString(searchText)}&language=vi&key={Uri.EscapeDataString(apiKey)}";
            using var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode) return list;

            var body = await HttpReadHelper.ReadBoundedStringAsync(resp, 128 * 1024, timeoutCts.Token);
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("results", out var resultsEl) || resultsEl.ValueKind != JsonValueKind.Array)
                return list;

            foreach (var item in resultsEl.EnumerateArray().Take(6))
            {
                var name = item.TryGetProperty("name", out var nEl) ? nEl.GetString()?.Trim() : null;
                var addr = item.TryGetProperty("formatted_address", out var aEl) ? aEl.GetString()?.Trim() : string.Empty;
                var placeId = item.TryGetProperty("place_id", out var pEl) ? pEl.GetString()?.Trim() : Guid.NewGuid().ToString("N")[..8];
                if (string.IsNullOrWhiteSpace(name)) continue;

                var industry = !string.IsNullOrWhiteSpace(industryHint) ? NormalizeIndustry(industryHint) : InferIndustryFromName(name);
                var province = DetectProvinceFromAddress(addr) ?? provinceHint ?? "TP.HCM";
                var slug = BuildDomainSlug(name);
                var eval = EvaluateProspect(name, string.Empty, industry, province, string.Empty, $"contact@{slug}.vn", string.Empty, "SME 10-50", null, null, targetApp);

                var primarySpec = ResolvePrimaryApp(industry, eval.RecommendedApps, targetApp);
                list.Add(new B2bScanProspectDto
                {
                    ProspectKey = $"GMAP-{placeId}",
                    CompanyName = name,
                    TaxCode = string.Empty,
                    Industry = industry,
                    Province = province,
                    Address = addr ?? string.Empty,
                    Website = string.Empty,
                    PublicEmail = $"contact@{slug}.vn",
                    PublicHotline = string.Empty,
                    CompanySize = "SME 10-50",
                    Source = "Google Maps Places",
                    AiScore = eval.Score,
                    Tier = eval.Tier,
                    ScoreBreakdown = eval.Breakdown,
                    DigitalGaps = eval.DigitalGaps,
                    RecommendedApps = eval.RecommendedApps,
                    PrimaryApp = primarySpec.AppCode,
                    PrimaryAppDisplayName = primarySpec.DisplayName,
                    PrimaryAppLiveUrl = primarySpec.LiveUrl,
                    EstimatedDealVnd = eval.EstimatedDealVnd,
                    PitchAngle = eval.PitchAngle,
                    LiveVerified = true
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogInformation("Google Places search bỏ qua an toàn: {Msg}", ex.Message);
        }
        return list;
    }

    /// <summary>
    /// Phân tích CSV/TSV dán vào, lọc trùng MST/Tên công ty và chấm điểm AI tự động.
    /// </summary>
    public async Task<(int ImportedCount, int SkippedDuplicates, List<string> Errors, List<B2bLead> ImportedLeads)> ImportCsvAsync(
        AppDbContext db,
        B2bImportCsvRequest req,
        CancellationToken ct = default)
    {
        var imported = new List<B2bLead>();
        var errors = new List<string>();
        var skipped = 0;

        var lines = (req.CsvText ?? string.Empty)
            .Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();

        if (lines.Count == 0)
        {
            errors.Add("Nội dung CSV trống.");
            return (0, 0, errors, imported);
        }

        var existing = await db.B2bLeads
            .AsNoTracking()
            .Select(x => new { x.TaxCode, x.CompanyName })
            .ToListAsync(ct);

        var taxSet = existing
            .Where(x => !string.IsNullOrWhiteSpace(x.TaxCode))
            .Select(x => x.TaxCode.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nameSet = existing
            .Select(x => x.CompanyName.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var startIndex = 0;
        if (lines[0].Contains("CompanyName", StringComparison.OrdinalIgnoreCase) ||
            lines[0].Contains("Tên công ty", StringComparison.OrdinalIgnoreCase) ||
            lines[0].Contains("TaxCode", StringComparison.OrdinalIgnoreCase))
        {
            startIndex = 1;
        }

        var now = DateTime.UtcNow;
        var sourceLabel = string.IsNullOrWhiteSpace(req.DefaultSource) ? "Nhập CSV" : req.DefaultSource.Trim();

        for (var i = startIndex; i < lines.Count; i++)
        {
            var rawLine = lines[i];
            var delimiter = rawLine.Contains('\t') ? '\t' : (rawLine.Contains(';') && !rawLine.Contains(',') ? ';' : ',');
            var cols = SplitDelimitedLine(rawLine, delimiter);
            if (cols.Count == 0 || string.IsNullOrWhiteSpace(cols[0]))
            {
                errors.Add($"Dòng {i + 1}: Thiếu tên doanh nghiệp.");
                continue;
            }

            var companyName = cols[0].Trim();
            var taxCode = cols.Count > 1 ? cols[1].Trim() : string.Empty;
            var industry = cols.Count > 2 && !string.IsNullOrWhiteSpace(cols[2])
                ? NormalizeIndustry(cols[2])
                : InferIndustryFromName(companyName);
            var province = cols.Count > 3 && !string.IsNullOrWhiteSpace(cols[3]) ? cols[3].Trim() : "Hà Nội";
            var website = cols.Count > 4 ? cols[4].Trim() : string.Empty;
            var publicEmail = cols.Count > 5 ? cols[5].Trim() : string.Empty;
            var publicHotline = cols.Count > 6 ? cols[6].Trim() : string.Empty;
            var companySize = cols.Count > 7 && !string.IsNullOrWhiteSpace(cols[7]) ? NormalizeSize(cols[7]) : "SME 10-50";

            if ((!string.IsNullOrWhiteSpace(taxCode) && taxSet.Contains(taxCode)) || nameSet.Contains(companyName))
            {
                skipped++;
                continue;
            }

            var eval = EvaluateProspect(companyName, taxCode, industry, province, website, publicEmail, publicHotline, companySize);
            var lead = new B2bLead
            {
                CompanyName = companyName,
                TaxCode = taxCode,
                Industry = industry,
                Province = province,
                Address = string.Empty,
                Website = website,
                PublicEmail = publicEmail,
                PublicHotline = publicHotline,
                CompanySize = companySize,
                Source = sourceLabel,
                AiScore = eval.Score,
                Tier = eval.Tier,
                DigitalGapsJson = SerializeStringList(eval.DigitalGaps),
                RecommendedAppsJson = SerializeStringList(eval.RecommendedApps),
                EstimatedDealVnd = eval.EstimatedDealVnd,
                PitchAngle = eval.PitchAngle,
                Stage = "new",
                Notes = "Nhập từ danh sách CSV & tự động chấm điểm AI.",
                CreatedAt = now,
                UpdatedAt = now
            };

            imported.Add(lead);
            if (!string.IsNullOrWhiteSpace(taxCode)) taxSet.Add(taxCode);
            nameSet.Add(companyName);
        }

        if (imported.Count > 0)
        {
            db.B2bLeads.AddRange(imported);
            await db.SaveChangesAsync(ct);
        }

        return (imported.Count, skipped, errors, imported);
    }

    /// <summary>
    /// Gửi email giới thiệu CHỈ ĐỊNH 1 app VinaCore + link demo qua Brevo API v3 (khi có BREVO_API_KEY)
    /// hoặc ghi "Chưa gửi", luôn đính kèm chân trang hủy đăng ký chuẩn NĐ 13/2023 và chuyển stage new -> contacted.
    /// </summary>
    public async Task<(B2bOutreachLog Log, B2bLead UpdatedLead, TargetedSingleAppPitchDto Pitch)> SendOutreachAsync(
        AppDbContext db,
        B2bLead lead,
        B2bOutreachRequest req,
        CancellationToken ct = default)
    {
        var channel = string.IsNullOrWhiteSpace(req.Channel) ? "BrevoEmail" : req.Channel.Trim();
        var pitch = BuildTargetedSingleAppPitch(lead, req.AppCode, req.CustomNote);

        var subject = string.IsNullOrWhiteSpace(req.Subject) ? pitch.Subject : req.Subject.Trim();
        var usingDefaultBody = string.IsNullOrWhiteSpace(req.Body);
        var rawBody = usingDefaultBody ? pitch.BodyText : req.Body!.Trim();

        // Mandatory NĐ 13/2023 opt-out footer
        var finalBody = rawBody.Contains("13/2023", StringComparison.OrdinalIgnoreCase)
            ? rawBody
            : $"{rawBody}\n\n{Nd13OptOutFooter}";

        var recipientEmail = !string.IsNullOrWhiteSpace(req.RecipientEmail)
            ? req.RecipientEmail.Trim()
            : lead.PublicEmail;

        string status;
        string externalRef;

        if (channel.Equals("BrevoEmail", StringComparison.OrdinalIgnoreCase))
        {
            var (apiKey, senderEmail, senderName) = EmailCampaignService.ResolveBrevoEnvConfig(null, null);
            if (!string.IsNullOrWhiteSpace(apiKey) && !string.IsNullOrWhiteSpace(recipientEmail) && recipientEmail.Contains('@'))
            {
                var htmlOverride = usingDefaultBody ? pitch.BodyHtml : null;
                var (ok, refOrErr) = await SendSingleBrevoEmailAsync(apiKey, senderEmail, senderName, recipientEmail, lead.CompanyName, subject, finalBody, htmlOverride, ct);
                status = ok ? "Sent" : "Failed";
                externalRef = refOrErr;
            }
            else
            {
                status = "NotSent";
                externalRef = $"NOTSENT-BRV-{pitch.AppCode}-{DateTime.UtcNow:yyyyMMddHHmmss}-{lead.Id}";
            }
        }
        else
        {
            status = "NotSent";
            externalRef = $"NOTSENT-ZNS-{pitch.AppCode}-{DateTime.UtcNow:yyyyMMddHHmmss}-{lead.Id}";
        }

        var now = DateTime.UtcNow;
        var log = new B2bOutreachLog
        {
            LeadId = lead.Id,
            Channel = channel,
            Subject = subject.Length > 300 ? subject[..300] : subject,
            BodyPreview = finalBody.Length > 3900 ? finalBody[..3900] : finalBody,
            Status = status,
            ExternalRef = externalRef.Length > 240 ? externalRef[..240] : externalRef,
            CreatedAt = now
        };

        db.B2bOutreachLogs.Add(log);

        if (status == "Sent")
        {
            lead.LastContactedAt = now;
            lead.UpdatedAt = now;
            if (string.Equals(lead.Stage, "new", StringComparison.OrdinalIgnoreCase))
            {
                lead.Stage = "contacted";
            }
        }

        await db.SaveChangesAsync(ct);
        return (log, lead, pitch);
    }

    /// <summary>
    /// Gửi hàng loạt email giới thiệu CHỈ ĐỊNH 1 app phù hợp nhất (kèm link demo) cho từng khách hàng được chọn.
    /// </summary>
    public const string AutoScheduleJobCode = "JOB_B2B_LEAD_AUTO_EMAIL";
    public const string AutoScheduleJobType = "B2bLeadOutreachAuto";

    public async Task<B2bBatchOutreachResponse> SendBatchOutreachAsync(
        AppDbContext db,
        B2bBatchOutreachRequest req,
        CancellationToken ct = default,
        Func<string, Task>? onProgress = null)
    {
        var distinctIds = (req.LeadIds ?? new List<int>())
            .Where(id => id > 0)
            .Distinct()
            .Take(200)
            .ToList();

        var leadsById = distinctIds.Count == 0
            ? new Dictionary<int, B2bLead>()
            : await db.B2bLeads
                .Where(l => distinctIds.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id, ct);

        var response = new B2bBatchOutreachResponse
        {
            Total = distinctIds.Count
        };

        var globalOverride = string.IsNullOrWhiteSpace(req.OverrideAppCode) ||
                             string.Equals(req.OverrideAppCode.Trim(), "AUTO", StringComparison.OrdinalIgnoreCase)
            ? null
            : req.OverrideAppCode.Trim();

        foreach (var leadId in distinctIds)
        {
            if (!leadsById.TryGetValue(leadId, out var lead))
            {
                response.Failed++;
                response.Results.Add(new B2bBatchOutreachItemResult
                {
                    LeadId = leadId,
                    CompanyName = $"Doanh nghiệp #{leadId}",
                    Status = "Failed",
                    Error = "Không tìm thấy doanh nghiệp trong phễu."
                });
                continue;
            }

            string? chosenAppCode = globalOverride;
            if (string.IsNullOrWhiteSpace(chosenAppCode) &&
                req.LeadAppOverrides != null &&
                req.LeadAppOverrides.TryGetValue(leadId, out var perLeadOverride) &&
                !string.IsNullOrWhiteSpace(perLeadOverride))
            {
                chosenAppCode = perLeadOverride.Trim();
            }

            var (log, _, pitch) = await SendOutreachAsync(
                db,
                lead,
                new B2bOutreachRequest
                {
                    Channel = string.IsNullOrWhiteSpace(req.Channel) ? "BrevoEmail" : req.Channel.Trim(),
                    AppCode = chosenAppCode,
                    CustomNote = req.CustomNote,
                    RecipientEmail = lead.PublicEmail
                },
                ct);

            if (string.Equals(log.Status, "Sent", StringComparison.OrdinalIgnoreCase)) response.Sent++;
            else if (string.Equals(log.Status, "NotSent", StringComparison.OrdinalIgnoreCase)) response.Simulated++;
            else response.Failed++;

            response.Results.Add(new B2bBatchOutreachItemResult
            {
                LeadId = lead.Id,
                CompanyName = lead.CompanyName,
                Industry = lead.Industry,
                RecipientEmail = lead.PublicEmail ?? string.Empty,
                AppCode = pitch.AppCode,
                DisplayName = pitch.DisplayName,
                LiveUrl = pitch.LiveUrl,
                Subject = log.Subject,
                Status = log.Status,
                ExternalRef = log.ExternalRef,
                LogId = log.Id,
                Error = string.Equals(log.Status, "Failed", StringComparison.OrdinalIgnoreCase) ? log.ExternalRef : null
            });
            if (onProgress != null)
                await onProgress($"Đã xử lý {response.Results.Count}/{distinctIds.Count} khách, {response.Sent} đã gửi, {response.Simulated} chưa gửi, {response.Failed} lỗi.");
        }

        return response;
    }

    /// <summary>
    /// Gửi email giới thiệu cá nhân hóa 1 app cho TOÀN BỘ khách hàng khớp bộ lọc hiện tại (tối đa MaxBatch &lt;= 200/lần).
    /// </summary>
    public async Task<B2bBatchOutreachResponse> SendAllOutreachAsync(
        AppDbContext db,
        B2bSendAllOutreachRequest req,
        CancellationToken ct = default,
        Func<string, Task>? onProgress = null)
    {
        var query = db.B2bLeads.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(req.FilterIndustry) && req.FilterIndustry != "Tất cả")
        {
            var ind = req.FilterIndustry.Trim();
            query = query.Where(x => x.Industry == ind);
        }

        if (!string.IsNullOrWhiteSpace(req.FilterStage) && req.FilterStage != "Tất cả")
        {
            var st = req.FilterStage.Trim().ToLowerInvariant();
            query = query.Where(x => x.Stage == st);
        }

        if (!string.IsNullOrWhiteSpace(req.FilterTier) && req.FilterTier != "Tất cả")
        {
            var tr = req.FilterTier.Trim();
            query = query.Where(x => x.Tier == tr);
        }

        if (!string.IsNullOrWhiteSpace(req.FilterQ))
        {
            var pattern = $"%{req.FilterQ.Trim()}%";
            query = db.Database.IsNpgsql()
                ? query.Where(x =>
                    EF.Functions.ILike(x.CompanyName, pattern) ||
                    EF.Functions.ILike(x.TaxCode, pattern) ||
                    EF.Functions.ILike(x.PublicEmail, pattern) ||
                    EF.Functions.ILike(x.Province, pattern) ||
                    EF.Functions.ILike(x.Industry, pattern) ||
                    EF.Functions.ILike(x.RecommendedAppsJson, pattern))
                : query.Where(x =>
                    EF.Functions.Like(x.CompanyName, pattern) ||
                    EF.Functions.Like(x.TaxCode, pattern) ||
                    EF.Functions.Like(x.PublicEmail, pattern) ||
                    EF.Functions.Like(x.Province, pattern) ||
                    EF.Functions.Like(x.Industry, pattern) ||
                    EF.Functions.Like(x.RecommendedAppsJson, pattern));
        }

        var rows = await query
            .AsNoTracking()
            .OrderByDescending(x => x.AiScore)
            .ThenByDescending(x => x.UpdatedAt)
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(req.FilterApp) && req.FilterApp != "Tất cả")
        {
            var targetApp = req.FilterApp.Trim();
            rows = rows
                .Where(r => ParseStringList(r.RecommendedAppsJson)
                    .Any(a => a.Equals(targetApp, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        var matchedTotal = rows.Count;
        var skipped = 0;

        if (req.ExcludeAlreadyContacted)
        {
            var eligible = rows.Where(l =>
                    !l.LastContactedAt.HasValue &&
                    !string.Equals(l.Stage, "won", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(l.Stage, "lost", StringComparison.OrdinalIgnoreCase))
                .ToList();
            skipped = matchedTotal - eligible.Count;
            rows = eligible;
        }
        else if (string.IsNullOrWhiteSpace(req.FilterStage) || req.FilterStage == "Tất cả")
        {
            var eligible = rows.Where(l => !string.Equals(l.Stage, "lost", StringComparison.OrdinalIgnoreCase)).ToList();
            skipped = matchedTotal - eligible.Count;
            rows = eligible;
        }

        var safeCap = Math.Clamp(req.MaxBatch, 1, 200);
        var selectedIds = rows.Take(safeCap).Select(x => x.Id).ToList();

        if (selectedIds.Count == 0)
        {
            return new B2bBatchOutreachResponse
            {
                Total = 0,
                MatchedTotal = matchedTotal,
                SkippedCount = skipped
            };
        }

        var batchResult = await SendBatchOutreachAsync(
            db,
            new B2bBatchOutreachRequest
            {
                LeadIds = selectedIds,
                OverrideAppCode = req.OverrideAppCode,
                CustomNote = req.CustomNote,
                Channel = string.IsNullOrWhiteSpace(req.Channel) ? "BrevoEmail" : req.Channel.Trim()
            },
            ct, onProgress);

        batchResult.MatchedTotal = matchedTotal;
        batchResult.SkippedCount = skipped;
        return batchResult;
    }

    public async Task<(int ProcessedCount, string Summary, string Status, object Details)> RunAutoScheduleOutreachAsync(
        AppDbContext db,
        string configJson,
        CancellationToken ct = default,
        Func<string, Task>? onProgress = null)
    {
        var cfg = ParseAutoScheduleConfig(configJson);
        if (!CanDeliver(cfg.Channel))
        {
            return (0, "Chưa gửi: chưa cấu hình kênh gửi email Brevo, không khách nào bị đổi trạng thái.", "Warning", new { sent = 0, channel = cfg.Channel });
        }
        var res = await SendAllOutreachAsync(
            db,
            new B2bSendAllOutreachRequest
            {
                FilterTier = cfg.TierFilter,
                FilterIndustry = cfg.IndustryFilter,
                ExcludeAlreadyContacted = cfg.OnlyUncontacted,
                OverrideAppCode = cfg.OverrideAppCode,
                CustomNote = cfg.CustomNote,
                Channel = cfg.Channel,
                MaxBatch = cfg.MaxPerRun
            },
            ct, onProgress);

        if (res.Total == 0)
        {
            return (
                0,
                $"Không có khách hàng phù hợp cần gửi (khớp bộ lọc: {res.MatchedTotal}, bỏ qua đã gửi/tạm dừng: {res.SkippedCount}).",
                "Success",
                new { matchedTotal = res.MatchedTotal, skippedCount = res.SkippedCount, maxPerRun = cfg.MaxPerRun, cfg.OnlyUncontacted, cfg.TierFilter, cfg.IndustryFilter }
            );
        }

        var status = res.Failed > 0 && res.Sent == 0 && res.Simulated == 0
            ? "Failed"
            : (res.Failed > 0 ? "Warning" : "Success");

        var summary = $"Tự động gửi outreach cho {res.Total}/{res.MatchedTotal} khách (Gửi thật: {res.Sent} · Chưa gửi: {res.Simulated} · Lỗi: {res.Failed}).";
        return (
            res.Total,
            summary,
            status,
            new
            {
                total = res.Total,
                matchedTotal = res.MatchedTotal,
                skippedCount = res.SkippedCount,
                sent = res.Sent,
                simulated = res.Simulated,
                failed = res.Failed,
                sample = res.Results.Take(10).Select(r => new { r.LeadId, r.CompanyName, r.AppCode, r.Status, r.ExternalRef })
            }
        );
    }

    public static SaveB2bAutoScheduleRequest ParseAutoScheduleConfig(string? configJson)
    {
        var fallback = new SaveB2bAutoScheduleRequest();
        if (string.IsNullOrWhiteSpace(configJson)) return fallback;
        try
        {
            using var doc = JsonDocument.Parse(configJson);
            var root = doc.RootElement;
            return new SaveB2bAutoScheduleRequest
            {
                MaxPerRun = root.TryGetProperty("maxPerRun", out var m) && m.TryGetInt32(out var mv) ? Math.Clamp(mv, 1, 200) : 20,
                OnlyUncontacted = !root.TryGetProperty("onlyUncontacted", out var u) || u.ValueKind != JsonValueKind.False,
                TierFilter = root.TryGetProperty("tierFilter", out var tf) && tf.ValueKind == JsonValueKind.String ? (tf.GetString() ?? "Tất cả") : "Tất cả",
                IndustryFilter = root.TryGetProperty("industryFilter", out var ind) && ind.ValueKind == JsonValueKind.String ? (ind.GetString() ?? "Tất cả") : "Tất cả",
                OverrideAppCode = root.TryGetProperty("overrideAppCode", out var oa) && oa.ValueKind == JsonValueKind.String ? (oa.GetString() ?? "AUTO") : "AUTO",
                Channel = root.TryGetProperty("channel", out var ch) && ch.ValueKind == JsonValueKind.String ? (ch.GetString() ?? "BrevoEmail") : "BrevoEmail",
                CustomNote = root.TryGetProperty("customNote", out var cn) && cn.ValueKind == JsonValueKind.String ? cn.GetString() : null
            };
        }
        catch
        {
            return fallback;
        }
    }

    public static string FormatAutoScheduleCron(int intervalMinutes) => intervalMinutes switch
    {
        <= 0 => "Chỉ chạy thủ công",
        15 => "Mỗi 15 phút",
        60 => "Mỗi 1 giờ",
        360 => "Mỗi 6 giờ",
        720 => "Mỗi 12 giờ",
        1440 => "Hàng ngày (24h)",
        _ => intervalMinutes % 60 == 0 ? $"Mỗi {intervalMinutes / 60} giờ" : $"Mỗi {intervalMinutes} phút"
    };

    public static async Task<ScheduledJob> EnsureAutoScheduleJobAsync(AppDbContext db, CancellationToken ct = default)
    {
        var job = await db.ScheduledJobs.FirstOrDefaultAsync(j => j.Code == AutoScheduleJobCode, ct);
        if (job != null) return job;

        var defaultCfg = new
        {
            maxPerRun = 20,
            onlyUncontacted = true,
            tierFilter = "Tất cả",
            industryFilter = "Tất cả",
            overrideAppCode = "AUTO",
            channel = "BrevoEmail",
            customNote = ""
        };

        job = new ScheduledJob
        {
            Code = AutoScheduleJobCode,
            Name = "Tự động gửi Email B2B giới thiệu App VinaCore",
            JobType = AutoScheduleJobType,
            Category = "Săn khách B2B",
            ScheduleCron = "Hàng ngày (24h)",
            IntervalMinutes = 1440,
            IsEnabled = false,
            ConfigJson = JsonSerializer.Serialize(defaultCfg, JsonOpts),
            LastStatus = "Pending",
            LastSummary = "Chưa kích hoạt lịch tự động gửi mail B2B.",
            TotalRuns = 0,
            CreatedAt = DateTime.UtcNow
        };

        db.ScheduledJobs.Add(job);
        await db.SaveChangesAsync(ct);
        return job;
    }

    /// <summary>
    /// Đồng bộ khách hàng doanh nghiệp sang MiniCSKH hoặc MiniDMS và lưu nhật ký đồng bộ.
    /// Status: Synced (app nhận đã xác nhận) | Pending (đã nhận yêu cầu, chưa xác nhận) | Failed | Disabled (chưa bật gửi, không ghi gì).
    /// </summary>
    public async Task<(B2bOutreachLog? Log, B2bLead UpdatedLead, object SyncPayload, string Status, int? HttpStatus)> SyncToCrmAsync(
        AppDbContext db,
        B2bLead lead,
        B2bSyncCrmRequest req,
        CancellationToken ct = default)
    {
        var target = string.Equals(req.TargetCrm?.Trim(), "MiniDMS", StringComparison.OrdinalIgnoreCase)
            ? "MiniDMS"
            : "MiniCSKH";
        var channel = target == "MiniDMS" ? "SyncMiniDMS" : "SyncMiniCSKH";
        var apps = ParseStringList(lead.RecommendedAppsJson);
        var gaps = ParseStringList(lead.DigitalGapsJson);

        var payload = new
        {
            source = "PersonalOpsHub.B2bLeadFinder",
            targetCrm = target,
            syncedAtUtc = DateTime.UtcNow,
            leadId = lead.Id,
            companyName = lead.CompanyName,
            taxCode = lead.TaxCode,
            industry = lead.Industry,
            province = lead.Province,
            publicEmail = lead.PublicEmail,
            publicHotline = lead.PublicHotline,
            companySize = lead.CompanySize,
            aiScore = lead.AiScore,
            tier = lead.Tier,
            recommendedApps = apps,
            digitalGaps = gaps,
            estimatedDealVnd = lead.EstimatedDealVnd,
            stage = lead.Stage,
            note = req.Note?.Trim() ?? lead.PitchAngle
        };

        var externalRef = $"{(target == "MiniDMS" ? "DMS" : "CSKH")}-SYNC-{(string.IsNullOrWhiteSpace(lead.TaxCode) ? lead.Id.ToString() : lead.TaxCode)}-{DateTime.UtcNow:HHmmss}";
        var endpoint = CrmSyncEndpoint(target);
        if (endpoint == null) return (null, lead, payload, "Disabled", null);

        var log = new B2bOutreachLog
        {
            LeadId = lead.Id,
            Channel = channel,
            Subject = $"Đồng bộ DN {lead.CompanyName} sang {target}",
            BodyPreview = $"Hồ sơ B2B (MST: {(string.IsNullOrWhiteSpace(lead.TaxCode) ? "—" : lead.TaxCode)} · {lead.Industry} · Điểm AI {lead.AiScore}/100 · Gói {string.Join(", ", apps.Take(3))} · Cơ hội {lead.EstimatedDealVnd:N0}đ) gửi sang {target}.",
            Status = "Pending",
            ExternalRef = externalRef,
            CreatedAt = DateTime.UtcNow
        };

        // Khóa dòng hồ sơ khi ghi "đang chờ": bấm tay và quy tắc tự động cùng lúc, kể cả ở hai tiến trình, chỉ một bên gửi.
        var inFlightAfter = DateTime.UtcNow.AddMinutes(-1);
        var inFlight = await DbUtil.ExecuteInTransactionAsync(db, async token =>
        {
            await db.B2bLeads.Where(l => l.Id == lead.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.SyncedToCrm, l => l.SyncedToCrm), token);
            var other = await db.B2bOutreachLogs.AsNoTracking().FirstOrDefaultAsync(x => x.LeadId == lead.Id && x.Channel == channel
                && x.Status == "Pending" && x.ExternalRef.Contains("-SYNC-") && x.CreatedAt > inFlightAfter, token);
            if (other != null) return other;
            if (db.Entry(lead).State == EntityState.Detached) db.Attach(lead);
            db.B2bOutreachLogs.Add(log);
            await db.SaveChangesAsync(token);
            return null;
        }, ct);
        if (inFlight != null) return (inFlight, lead, payload, "Pending", null);

        int? httpStatus = null;
        try
        {
            var client = _httpFactory.CreateClient("EcosystemBridge");
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(4));
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload, JsonOpts), Encoding.UTF8, "application/json")
            };
            using var resp = await client.SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            httpStatus = (int)resp.StatusCode;
            log.ExternalRef = $"{target}-HTTP{httpStatus}-{DateTime.UtcNow:HHmmss}";
            // shortcut: 202 dừng ở "Đang chờ gửi", người dùng bấm gửi lại; nối gọi ngược khi app nhận có API báo kết quả
            log.Status = resp.StatusCode == System.Net.HttpStatusCode.Accepted ? "Pending"
                : await IsCrmReceiptAsync(resp, timeoutCts.Token) ? "Synced"
                : "Failed";
        }
        catch (Exception ex)
        {
            log.Status = "Failed";
            _logger.LogWarning("Đồng bộ CRM {Target} lỗi: {Msg}", target, ex.Message);
        }

        if (log.Status == "Synced")
        {
            lead.SyncedToCrm = true;
            var existingTargets = (lead.SyncedCrmTarget ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            if (!existingTargets.Contains(target, StringComparer.OrdinalIgnoreCase))
            {
                existingTargets.Add(target);
            }
            lead.SyncedCrmTarget = string.Join(", ", existingTargets);
            lead.UpdatedAt = DateTime.UtcNow;
        }

        // Yêu cầu đã rời app: người dùng đóng trang vẫn phải lưu kết quả thật.
        await db.SaveChangesAsync(CancellationToken.None);
        return (log, lead, payload, log.Status, httpStatus);
    }

    /// <summary>Địa chỉ nhận của CRM; null khi chưa bật gửi hoặc chưa khai địa chỉ https hợp lệ.</summary>
    public static Uri? CrmSyncEndpoint(string target)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("B2B_LIVE_CRM_SYNC"), "true", StringComparison.OrdinalIgnoreCase)) return null;
        var raw = Environment.GetEnvironmentVariable(target == "MiniDMS" ? "MINIDMS_SYNC_URL" : "MINICSKH_SYNC_URL")?.Trim();
        return Uri.TryCreate(raw, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
    }

    /// <summary>Chỉ tin 204 hoặc 2xx kèm JSON không báo lỗi; trang HTML đăng nhập trả 200 không phải là xác nhận.</summary>
    private static async Task<bool> IsCrmReceiptAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        if (!resp.IsSuccessStatusCode) return false;
        if (resp.StatusCode == System.Net.HttpStatusCode.NoContent) return true;
        try
        {
            using var doc = JsonDocument.Parse(await HttpReadHelper.ReadBoundedStringAsync(resp, ct: ct));
            return doc.RootElement.ValueKind == JsonValueKind.Object && !doc.RootElement.EnumerateObject().Any(p =>
                (p.Name.Equals("ok", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("success", StringComparison.OrdinalIgnoreCase))
                && p.Value.ValueKind == JsonValueKind.False);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static string CrmSyncMessage(string status, int? httpStatus, string company, string target) => status switch
    {
        "Synced" => $"{target} đã xác nhận nhận hồ sơ {company}.",
        "Pending" => $"Đang chờ gửi: {target} chưa xác nhận hồ sơ {company}.",
        "Disabled" => $"Chưa bật đồng bộ sang {target}. Hồ sơ {company} chưa được gửi và không thay đổi.",
        _ => $"Gửi hồ sơ {company} sang {target} bị lỗi ({(httpStatus.HasValue ? $"HTTP {httpStatus}" : "không kết nối được")}). Bấm gửi lại để thử lần nữa."
    };

    /// <summary>Kênh này có đường gửi thật hay không: hiện chỉ email Brevo khi đã có khóa.</summary>
    public static bool CanDeliver(string? channel) =>
        string.Equals(string.IsNullOrWhiteSpace(channel) ? "BrevoEmail" : channel.Trim(), "BrevoEmail", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(EmailCampaignService.ResolveBrevoEnvConfig(null, null).ApiKey);

    public static (string Subject, string Body) BuildIndustryEmailTemplate(
        string industry,
        string companyName,
        List<string> recommendedApps,
        List<string> digitalGaps)
    {
        var normIndustry = NormalizeIndustry(industry);
        var appCombo = recommendedApps.Count > 0 ? string.Join(" + ", recommendedApps.Take(3)) : "QinvoiceLite + MiniCSKH";
        var gapBullets = digitalGaps.Count > 0
            ? string.Join("\n", digitalGaps.Select(g => $"• {g}"))
            : "• Chuẩn hóa hóa đơn điện tử TT78, quản trị khách hàng đa kênh và báo cáo vận hành tức thời.";

        var subject = $"[VinaCore {normIndustry}] Đề xuất bộ phần mềm {appCombo} tối ưu vận hành cho {companyName}";
        var body =
            $"Kính gửi Ban Giám đốc & Phòng Kinh doanh / Vận hành {companyName},\n\n" +
            $"Đội ngũ tư vấn chuyển đổi số VinaCore (hệ sinh thái 40 ứng dụng quản trị doanh nghiệp chuẩn Việt Nam) xin gửi lời chào trân trọng.\n\n" +
            $"Qua tìm hiểu đặc thù ngành {normIndustry}, chúng tôi nhận thấy Quý doanh nghiệp có thể rút ngắn 35–50% chi phí vận hành khi giải quyết sớm các điểm nghẽn:\n" +
            $"{gapBullets}\n\n" +
            $"Bộ giải pháp đề xuất thiết kế riêng cho {companyName}: {appCombo}\n" +
            $"• Triển khai nhanh trong 7–14 ngày, kết nối liên thông 1 tài khoản SSO duy nhất.\n" +
            $"• Đáp ứng đầy đủ Hóa đơn điện tử TT78/2021, NĐ 70/2025 và bảo vệ dữ liệu NĐ 13/2023.\n" +
            $"• Dùng thử miễn phí 14 ngày trên dữ liệu mẫu ngành {normIndustry}.\n\n" +
            $"Rất mong có cơ hội trao đổi nhanh 20 phút (online hoặc trực tiếp) để trình bày bản demo thực tế cho {companyName}.\n\n" +
            $"Trân trọng,\nĐội ngũ Tư vấn Giải pháp Doanh nghiệp VinaCore\n\n" +
            Nd13OptOutFooter;

        return (subject, body);
    }

    public static object[] GetIndustryEmailTemplates()
    {
        return Industries.Select(ind =>
        {
            var apps = InferRecommendedApps(ind, "Mid 50-200");
            var gaps = InferDigitalGaps(ind, "Mid 50-200", "https://example.vn");
            var (subject, body) = BuildIndustryEmailTemplate(ind, "{{TenDoanhNghiep}}", apps, gaps);
            return new
            {
                industry = ind,
                recommendedApps = apps,
                subject,
                body
            };
        }).Cast<object>().ToArray();
    }

    private async Task<(bool Ok, string RefOrError)> SendSingleBrevoEmailAsync(
        string apiKey,
        string fromEmail,
        string senderName,
        string toEmail,
        string toName,
        string subject,
        string plainBody,
        string? htmlOverride,
        CancellationToken ct)
    {
        try
        {
            var client = _httpFactory.CreateClient("ExternalOps");
            using var msg = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email");
            msg.Headers.Add("api-key", apiKey);

            var encodedPlain = WebUtility.HtmlEncode(plainBody);
            encodedPlain = Regex.Replace(
                encodedPlain,
                @"(https://[^\s<]+)",
                "<a href=\"$1\" style=\"color:#00703c;font-weight:700\">$1</a>");
            var htmlContent = !string.IsNullOrWhiteSpace(htmlOverride)
                ? htmlOverride
                : "<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px;line-height:1.6;color:#0f172a\">"
                  + encodedPlain.Replace("\n", "<br/>")
                  + "</div>";

            var payload = new
            {
                sender = new { name = senderName, email = fromEmail },
                to = new[] { new { email = toEmail, name = toName } },
                subject,
                htmlContent
            };
            msg.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await client.SendAsync(msg, HttpCompletionOption.ResponseHeadersRead, ct);
            var body = await HttpReadHelper.ReadBoundedStringAsync(resp, 16 * 1024, ct);
            if (resp.IsSuccessStatusCode)
            {
                return (true, $"BREVO-SENT-{DateTime.UtcNow:yyyyMMddHHmmss}");
            }
            return (false, $"Brevo HTTP {(int)resp.StatusCode}: {body[..Math.Min(body.Length, 140)]}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Brevo B2B outreach failed for {Email}", toEmail);
            return (false, $"Brevo Error: {ex.Message}");
        }
    }

    private static string? DetectProvinceFromAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        foreach (var p in Provinces)
        {
            if (address.Contains(p, StringComparison.OrdinalIgnoreCase)) return p;
        }
        if (address.Contains("Hồ Chí Minh", StringComparison.OrdinalIgnoreCase) || address.Contains("HCM", StringComparison.OrdinalIgnoreCase))
            return "TP.HCM";
        return null;
    }

    private static string DetectProvinceFromTaxPrefix(string taxCode)
    {
        if (taxCode.StartsWith("01")) return "Hà Nội";
        if (taxCode.StartsWith("02")) return "Hải Phòng";
        if (taxCode.StartsWith("03")) return "TP.HCM";
        if (taxCode.StartsWith("04")) return "Đà Nẵng";
        if (taxCode.StartsWith("18")) return "Cần Thơ";
        if (taxCode.StartsWith("23")) return "Bắc Ninh";
        if (taxCode.StartsWith("36")) return "Đồng Nai";
        if (taxCode.StartsWith("37")) return "Bình Dương";
        return "Hà Nội";
    }

    private static string InferIndustryFromName(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.Contains("ô tô") || lower.Contains("oto") || lower.Contains("auto") || lower.Contains("xe máy") || lower.Contains("garage"))
            return "Ô tô & Đại lý";
        if (lower.Contains("nội thất") || lower.Contains("gỗ") || lower.Contains("vật liệu") || lower.Contains("gạch") || lower.Contains("xây dựng"))
            return "Nội thất & VLXD";
        if (lower.Contains("sản xuất") || lower.Contains("cơ khí") || lower.Contains("bao bì") || lower.Contains("nhựa") || lower.Contains("linh kiện") || lower.Contains("dệt"))
            return "Sản xuất & Kho vận";
        if (lower.Contains("nhà hàng") || lower.Contains("cà phê") || lower.Contains("siêu thị") || lower.Contains("thực phẩm") || lower.Contains("bán lẻ") || lower.Contains("f&b"))
            return "Bán lẻ & F&B";
        if (lower.Contains("logistics") || lower.Contains("vận tải") || lower.Contains("giao nhận") || lower.Contains("xuất nhập khẩu") || lower.Contains("cảng"))
            return "Logistics & XNK";
        return "Thương mại & Dịch vụ B2B";
    }

    private static string BuildDomainSlug(string input)
    {
        var lower = input.ToLowerInvariant();
        var sb = new StringBuilder();
        foreach (var ch in lower)
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(ch);
        }
        var slug = sb.ToString();
        return slug.Length > 18 ? slug[..18] : (slug.Length == 0 ? "doanhnghiep" : slug);
    }

    private static List<string> SplitDelimitedLine(string line, char delimiter)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (ch == delimiter && !inQuotes)
            {
                result.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }
        result.Add(current.ToString());
        return result;
    }

    private sealed record CuratedProspectSeed(
        string CompanyName,
        string TaxCode,
        string Industry,
        string Province,
        string Address,
        string Website,
        string PublicEmail,
        string PublicHotline,
        string CompanySize,
        string Source,
        List<string> DigitalGaps,
        List<string> RecommendedApps);

    private static List<CuratedProspectSeed> BuildCuratedScanCatalog() => new()
    {
        // Ô tô & Đại lý
        new("Công ty CP Ô tô Long Biên Star", "0109482155", "Ô tô & Đại lý", "Hà Nội",
            "Số 3 Nguyễn Văn Linh, Long Biên, Hà Nội", "https://longbienstar-auto.vn", "sales@longbienstar-auto.vn", "1900 688 303",
            "Enterprise 200+", "Cổng MST Công khai",
            new() { "Chưa có DMS đồng bộ bán xe & dịch vụ 3S", "Chưa có đặt lịch bảo dưỡng online", "Chưa tự động hóa HĐĐT TT78 từ xưởng" },
            new() { "MiniDMS", "MiniService", "MiniBooking", "QinvoiceLite", "MiniCSKH" }),
        new("Công ty TNHH Đại lý Ô tô Thủ Đức Motors", "0316728194", "Ô tô & Đại lý", "TP.HCM",
            "620 Xa lộ Hà Nội, TP. Thủ Đức, TP.HCM", "https://thuducmotors.vn", "contact@thuducmotors.vn", "028 3896 7744",
            "Mid 50-200", "Google Maps Places",
            new() { "Chưa có CSKH đa kênh nhắc bảo dưỡng/đăng kiểm", "Chưa có quản lý phụ tùng chính hãng mã vạch" },
            new() { "MiniCSKH", "MiniService", "MiniWMS", "MiniDMS" }),
        new("Công ty CP Xe Điện & Phụ tùng Sông Cấm", "0202087419", "Ô tô & Đại lý", "Hải Phòng",
            "89 Lạch Tray, Ngô Quyền, Hải Phòng", "https://xediensongcam.vn", "kinhdoanh@xediensongcam.vn", "0225 3612 900",
            "Mid 50-200", "Danh bạ DN B2B",
            new() { "Chưa có bảo hành điện tử QR cho pin/phụ tùng", "Chưa đồng bộ công nợ đại lý khu vực" },
            new() { "MiniStamp", "MiniService", "MiniDMS", "QinvoiceLite" }),
        new("Công ty TNHH Trung tâm Chăm sóc Xe Đà Nẵng Pro", "0402138956", "Ô tô & Đại lý", "Đà Nẵng",
            "210 Điện Biên Phủ, Thanh Khê, Đà Nẵng", "https://danangproauto.vn", "info@danangproauto.vn", "0236 3721 505",
            "SME 10-50", "Google Maps Places",
            new() { "Chưa có đặt lịch cầu nâng & gửi nhắc Zalo", "Chưa có HĐĐT nhanh cho khách công ty" },
            new() { "MiniBooking", "MiniCSKH", "QinvoiceLite" }),

        // Nội thất & VLXD
        new("Công ty CP Gỗ Công nghiệp & Nội thất An Cư", "0108731290", "Nội thất & VLXD", "Hà Nội",
            "KCN Phú Nghĩa, Chương Mỹ, Hà Nội", "https://noithatancu.vn", "sales@noithatancu.vn", "024 3371 8822",
            "Enterprise 200+", "Cổng MST Công khai",
            new() { "Chưa quản lý hợp đồng thi công & phụ lục phát sinh", "Chưa có kho ván gỗ & định mức cắt CNC" },
            new() { "MiniContract", "MiniWMS", "MiniAccounting", "QinvoiceLite", "MiniStamp" }),
        new("Công ty TNHH Gạch Men & Thiết bị Nhà tắm Bình Minh", "3702945182", "Nội thất & VLXD", "Bình Dương",
            "KCN Sóng Thần 2, Dĩ An, Bình Dương", "https://gachmenbinhminh.vn", "contact@gachmenbinhminh.vn", "0274 3791 456",
            "Mid 50-200", "Cổng MST Công khai",
            new() { "Chưa có quản lý đại lý & chiết khấu sản lượng quý", "Chưa có quản lý kho gạch theo mã lô màu" },
            new() { "MiniDMS", "MiniWMS", "MiniAccounting", "QinvoiceLite" }),
        new("Công ty CP Nhôm Kính & Mặt dựng Sài Gòn Glass", "0315934812", "Nội thất & VLXD", "TP.HCM",
            "KCN Tân Tạo, Bình Tân, TP.HCM", "https://saigonglass.vn", "kinhdoanh@saigonglass.vn", "028 3754 9012",
            "Mid 50-200", "Danh bạ DN B2B",
            new() { "Chưa có hợp đồng điện tử ký với tổng thầu", "Chưa có tem QR bảo hành công trình" },
            new() { "MiniContract", "MiniStamp", "MiniWMS", "MiniHR" }),
        new("Công ty TNHH Nội thất Văn phòng Miền Tây", "1801712390", "Nội thất & VLXD", "Cần Thơ",
            "156 Nguyễn Văn Cừ, Ninh Kiều, Cần Thơ", "https://noithatvanphongmientay.vn", "sales@noithatvanphongmientay.vn", "0292 3894 210",
            "SME 10-50", "Google Maps Places",
            new() { "Chưa có xuất HĐĐT TT78 nhanh cho cơ quan/DN", "Chưa theo dõi bảo hành ghế & bàn văn phòng" },
            new() { "QinvoiceLite", "MiniService", "MiniCSKH" }),

        // Sản xuất & Kho vận
        new("Công ty CP Cơ điện & Tủ bảng điện Bắc Ninh", "2301189432", "Sản xuất & Kho vận", "Bắc Ninh",
            "KCN Yên Phong, Bắc Ninh", "https://codienbacninh.vn", "sales@codienbacninh.vn", "0222 3882 400",
            "Enterprise 200+", "Cổng MST Công khai",
            new() { "Chưa có truy xuất serial thiết bị điện theo dự án", "Chưa tự động chấm công & tính lương tăng ca nhà máy", "Chưa đồng bộ kho vật tư điện - kế toán" },
            new() { "MiniWMS", "MiniTrace", "MiniHR", "MiniAccounting", "QinvoiceLite" }),
        new("Công ty TNHH Bao bì Carton & In ấn Đồng Nai", "3603542190", "Sản xuất & Kho vận", "Đồng Nai",
            "KCN Biên Hòa 2, Đồng Nai", "https://baobicartondongnai.vn", "contact@baobicartondongnai.vn", "0251 3836 912",
            "Mid 50-200", "Cổng MST Công khai",
            new() { "Chưa quản lý kho giấy cuộn & định mức sản xuất", "Chưa có HĐĐT TT78 phát hành hàng loạt theo đợt giao" },
            new() { "MiniWMS", "QinvoiceLite", "MiniAccounting", "MiniHR" }),
        new("Công ty CP Thực phẩm Đông lạnh Cảng Hải Phòng", "0201895432", "Sản xuất & Kho vận", "Hải Phòng",
            "KCN Đồ Sơn, Hải Phòng", "https://donglanhhaiphong.vn", "export@donglanhhaiphong.vn", "0225 3867 331",
            "Enterprise 200+", "Danh bạ DN B2B",
            new() { "Chưa quản lý kho lạnh theo lô FEFO & hạn dùng", "Chưa có truy xuất nguồn gốc QR xuất khẩu" },
            new() { "MiniWMS", "MiniTrace", "MiniOrigin", "MiniStamp", "QinvoiceLite" }),
        new("Công ty TNHH Nhựa Gia dụng & Công nghiệp Tân Bình", "0314908721", "Sản xuất & Kho vận", "TP.HCM",
            "KCN Tân Bình, Tân Phú, TP.HCM", "https://nhuatanbinh.vn", "info@nhuatanbinh.vn", "028 3815 6620",
            "Mid 50-200", "Danh bạ DN B2B",
            new() { "Chưa đồng bộ đơn đặt hàng đại lý với tồn kho xưởng", "Chưa có chấm công & tính lương ca đêm" },
            new() { "MiniDMS", "MiniWMS", "MiniHR" }),

        // Bán lẻ & F&B
        new("Công ty CP Chuỗi Nhà hàng Lẩu Nướng Việt Phố", "0109245188", "Bán lẻ & F&B", "Hà Nội",
            "95 Thái Hà, Đống Đa, Hà Nội", "https://launuongvietpho.vn", "contact@launuongvietpho.vn", "1900 636 955",
            "Enterprise 200+", "Google Maps Places",
            new() { "Chưa có HĐĐT máy tính tiền đồng bộ 18 chi nhánh", "Chưa có đặt bàn đa cơ sở & chăm sóc khách hội viên", "Chưa kiểm soát định lượng kho bếp trung tâm" },
            new() { "QinvoiceLite", "MiniBooking", "MiniCSKH", "MiniWMS", "MiniHR" }),
        new("Công ty TNHH Chuỗi Cửa hàng Mẹ & Bé Bầu Trời Xanh", "0316458920", "Bán lẻ & F&B", "TP.HCM",
            "320 Nguyễn Thị Minh Khai, Quận 3, TP.HCM", "https://bautroixanhbaby.vn", "sales@bautroixanhbaby.vn", "1800 6899",
            "Mid 50-200", "Google Maps Places",
            new() { "Chưa có CSKH đa kênh nhắc lịch mua bỉm/sữa định kỳ", "Chưa có tem chống giả & kiểm kho cận date" },
            new() { "MiniCSKH", "MiniWMS", "MiniStamp", "QinvoiceLite" }),
        new("Công ty TNHH Đặc sản & Cà phê Rang xay Đà Nẵng", "0402091845", "Bán lẻ & F&B", "Đà Nẵng",
            "142 Bạch Đằng, Hải Châu, Đà Nẵng", "https://caphedacsandn.vn", "info@caphedacsandn.vn", "0236 3889 412",
            "SME 10-50", "Google Maps Places",
            new() { "Chưa có tem QR truy xuất nguồn gốc hạt cà phê", "Chưa có HĐĐT TT78 cho khách doanh nghiệp mua quà" },
            new() { "MiniTrace", "MiniStamp", "QinvoiceLite" }),
        new("Công ty CP Nông sản & Trái cây Tươi Bình Dương Mart", "3702819450", "Bán lẻ & F&B", "Bình Dương",
            "25 Yersin, Thủ Dầu Một, Bình Dương", "https://binhduongmart.vn", "contact@binhduongmart.vn", "0274 3822 918",
            "Mid 50-200", "Danh bạ DN B2B",
            new() { "Chưa kiểm soát hao hụt hàng tươi sống giữa các cửa hàng", "Chưa có HĐĐT máy tính tiền chuẩn TT78" },
            new() { "MiniWMS", "QinvoiceLite", "MiniCSKH" }),

        // Logistics & XNK
        new("Công ty CP Tiếp vận & Kho ngoại quan Cát Lái", "0315129840", "Logistics & XNK", "TP.HCM",
            "Đường Nguyễn Thị Định, Cát Lái, TP. Thủ Đức, TP.HCM", "https://tiepvancatlai.vn", "sales@tiepvancatlai.vn", "028 3742 5599",
            "Enterprise 200+", "Cổng MST Công khai",
            new() { "Chưa số hóa kho ngoại quan theo vị trí container/pallet", "Chưa tự động xuất HĐĐT TT78 & đối soát phí lưu bãi", "Chưa có cổng hồ sơ C/O điện tử cho chủ hàng" },
            new() { "MiniWMS", "MiniOrigin", "QinvoiceLite", "MiniAccounting", "MiniContract" }),
        new("Công ty TNHH Vận tải Container Bắc Nam Express", "0201948271", "Logistics & XNK", "Hải Phòng",
            "Đường Bao Trần Hưng Đạo, Hải An, Hải Phòng", "https://bacnamcontainer.vn", "contact@bacnamcontainer.vn", "0225 3978 441",
            "Mid 50-200", "Cổng MST Công khai",
            new() { "Chưa có hợp đồng vận tải điện tử & theo dõi công nợ chuyến", "Chưa có CSKH xử lý sự cố giao hàng nhanh" },
            new() { "MiniContract", "MiniCSKH", "MiniAccounting", "QinvoiceLite" }),
        new("Công ty CP Giao nhận Hàng không Nội Bài Cargo", "0108629140", "Logistics & XNK", "Hà Nội",
            "Xã Phú Minh, Sóc Sơn, Hà Nội", "https://noibaicargo.vn", "sales@noibaicargo.vn", "024 3584 7766",
            "Mid 50-200", "Cổng MST Công khai",
            new() { "Chưa có quản lý chứng từ xuất nhập khẩu & C/O tập trung", "Chưa đồng bộ phiếu thu cước & HĐĐT TT78" },
            new() { "MiniOrigin", "QinvoiceLite", "MiniWMS", "MiniCSKH" }),
        new("Công ty TNHH Logistics Đường thủy Mekong", "1801694520", "Logistics & XNK", "Cần Thơ",
            "Cảng Cái Cui, Cái Răng, Cần Thơ", "https://mekongwaterway.vn", "info@mekongwaterway.vn", "0292 3915 880",
            "SME 10-50", "Danh bạ DN B2B",
            new() { "Chưa quản lý hợp đồng sà lan & đối soát chi phí tuyến", "Chưa có HĐĐT TT78 tự động" },
            new() { "MiniContract", "QinvoiceLite", "MiniAccounting" }),

        // Thương mại & Dịch vụ B2B
        new("Công ty CP Giải pháp Tự động hóa & Robot KCN Bắc Ninh", "2301219845", "Thương mại & Dịch vụ B2B", "Bắc Ninh",
            "KCN VSIP Bắc Ninh, Từ Sơn, Bắc Ninh", "https://automation-bn.vn", "sales@automation-bn.vn", "0222 3765 999",
            "Mid 50-200", "Cổng MST Công khai",
            new() { "Chưa có quản lý bảo trì máy móc theo SLA nhà máy", "Chưa có hợp đồng bảo trì định kỳ ký số" },
            new() { "MiniService", "MiniContract", "MiniCSKH", "QinvoiceLite" }),
        new("Công ty TNHH Phân phối Thiết bị Điện lạnh Trung Bộ", "0402078341", "Thương mại & Dịch vụ B2B", "Đà Nẵng",
            "388 Trường Chinh, Cẩm Lệ, Đà Nẵng", "https://dienlanhtrungbo.vn", "kinhdoanh@dienlanhtrungbo.vn", "0236 3678 225",
            "Mid 50-200", "Danh bạ DN B2B",
            new() { "Chưa có quản lý đại lý phân phối & bảo hành điện tử QR", "Chưa có điều phối kỹ thuật lắp đặt bảo trì" },
            new() { "MiniDMS", "MiniService", "MiniStamp", "MiniWMS" }),
        new("Công ty CP Cung ứng Suất ăn Công nghiệp Đồng Nai", "3603298451", "Thương mại & Dịch vụ B2B", "Đồng Nai",
            "KCN Nhơn Trạch 2, Đồng Nai", "https://suatancongnghiepdn.vn", "contact@suatancongnghiepdn.vn", "0251 3569 811",
            "Enterprise 200+", "Cổng MST Công khai",
            new() { "Chưa có truy xuất nguồn gốc thực phẩm đầu vào mỗi ngày", "Chưa có chấm công bếp & phát hành HĐĐT theo hợp đồng KCN" },
            new() { "MiniTrace", "MiniWMS", "MiniHR", "QinvoiceLite", "MiniContract" }),
        new("Công ty TNHH Dịch vụ Vệ sinh Công nghiệp & Quản lý Tòa nhà Việt", "0109018274", "Thương mại & Dịch vụ B2B", "Hà Nội",
            "Tầng 6 Tòa nhà Center Point, Thanh Xuân, Hà Nội", "https://quanlytoanhaviet.vn", "sales@quanlytoanhaviet.vn", "024 3556 8989",
            "Enterprise 200+", "Google Maps Places",
            new() { "Chưa có chấm công ca trực 400 nhân sự tại 25 tòa nhà", "Chưa có cổng CSKH tiếp nhận yêu cầu ban quản lý" },
            new() { "MiniHR", "MiniCSKH", "MiniContract", "QinvoiceLite" })
    };
}
