using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Cung cấp bản đồ kiến trúc Hệ sinh thái 35 ứng dụng đã xác minh và 14 Business Cases đầu-cuối (End-to-End).
/// </summary>
public sealed class EcosystemBlueprintService
{
    private static readonly (string Key, string Label, string Description)[] DomainCatalog =
    {
        (
            "sourcing_supply",
            "Tìm nguồn, Hải quan & Kho vận",
            "Nhập hàng TQ-VN, quản trị danh mục SKU, định giá biên lãi, C/O Form E, truy xuất nguồn gốc, kho vận MiniWMS và phân tích vĩ mô 10 năm."
        ),
        (
            "sales_distribution",
            "Bán hàng, Đại lý & Showroom",
            "Hệ thống bán hàng lõi 7 phân hệ, phân phối đại lý SOR/DC/VIN/LXX, đơn hàng đặt cọc, showroom 360° lái thử và khuyến mãi."
        ),
        (
            "aftersales_warranty",
            "Dịch vụ Sau bán, Phụ tùng & Bảo hiểm",
            "Đặt lịch xưởng, lệnh sửa chữa đa dòng RO, kho phụ tùng, hồ sơ VIN/tài sản, bảo hành NPP/Hãng và giám định bồi thường bảo hiểm."
        ),
        (
            "finance_tax_legal",
            "Tài chính, Hóa đơn, Ký số & Kế toán",
            "Hợp đồng kinh tế, ký số XAdES/OTP, thu hộ VietQR/VNPay/MoMo, đối soát sao kê, HĐĐT NĐ 70/2025, truyền nhận TVAN và kế toán kép."
        ),
        (
            "crm_loyalty",
            "Khách hàng, CSKH & Loyalty",
            "Chăm sóc khách hàng đa kênh 360°, chống bom COD, khảo sát sau dịch vụ 24h/72h/MACE, tích điểm thành viên và thông báo ZNS/Email."
        ),
        (
            "governance_infra",
            "Quản trị, Nhân sự & Hạ tầng",
            "Định danh OIDC/RS256 một cửa, phân quyền RBAC, nhân sự/hoa hồng/BHXH 2024, địa giới hành chính 2025, biểu mẫu duyệt và API Gateway."
        )
    };

    private static readonly EcosystemAppDto[] AppCatalog =
    {
        // 1. Tìm nguồn, Hải quan & Kho vận (8 apps)
        new()
        {
            Key = "personalopshub",
            Name = "PersonalOpsHub",
            Domain = "sourcing_supply",
            DomainLabel = "Tìm nguồn, Hải quan & Kho vận",
            RoleSummary = "Trung tâm điều phối tìm nguồn 1688, sổ cái lô hàng xuyên biên giới, mô phỏng 7 chế độ thuế 2026 & cầu nối hệ sinh thái.",
            LiveUrl = "https://personalopshub.onrender.com",
            HealthPath = "/api/v1/health",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minipim",
            Name = "MiniPIM",
            Domain = "sourcing_supply",
            DomainLabel = "Tìm nguồn, Hải quan & Kho vận",
            RoleSummary = "Quản trị danh mục sản phẩm chuẩn hóa (SKU, thuộc tính kỹ thuật, mã HS Code, nhãn phụ NĐ 43).",
            LiveUrl = "https://minipim-26na.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minipricing",
            Name = "MiniPricing",
            Domain = "sourcing_supply",
            DomainLabel = "Tìm nguồn, Hải quan & Kho vận",
            RoleSummary = "Động cơ định giá bán lẻ/đại lý, kiểm soát biên lãi gộp theo Landed Cost và ngưỡng hoàn COD.",
            LiveUrl = "https://minipricing-8wsn.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "miniorigin",
            Name = "MiniOrigin",
            Domain = "sourcing_supply",
            DomainLabel = "Tìm nguồn, Hải quan & Kho vận",
            RoleSummary = "Quản lý lô xuất xứ hàng hóa, chứng nhận C/O Form E (ACFTA) miễn thuế NK 0% và chuẩn dữ liệu KDE/CTE.",
            LiveUrl = "https://miniorigin-huug.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = true
        },
        new()
        {
            Key = "minitrace",
            Name = "MiniTrace",
            Domain = "sourcing_supply",
            DomainLabel = "Tìm nguồn, Hải quan & Kho vận",
            RoleSummary = "Ghi nhận chuỗi sự kiện truy xuất nguồn gốc (CTE) từ xưởng sản xuất, cửa khẩu thông quan đến kho VN.",
            LiveUrl = "https://minitrace-pfb4.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "miniwms",
            Name = "MiniWMS",
            Domain = "sourcing_supply",
            DomainLabel = "Tìm nguồn, Hải quan & Kho vận",
            RoleSummary = "Quản lý kho thông minh: phiếu nhập kho PNK, xuất bán PXK, hoàn COD nhập lại, xuất hủy lỗi & điều chuyển kho.",
            LiveUrl = "https://miniwms-iegk.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = true
        },
        new()
        {
            Key = "ministamp",
            Name = "MiniStamp",
            Domain = "sourcing_supply",
            DomainLabel = "Tìm nguồn, Hải quan & Kho vận",
            RoleSummary = "Cấp phát dải tem QR chống giả và cổng tra cứu xác thực nguồn gốc / kích hoạt bảo hành điện tử công khai.",
            LiveUrl = "https://ministamp-adcz.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = true
        },
        new()
        {
            Key = "macroflowatlas",
            Name = "MacroFlowAtlas",
            Domain = "sourcing_supply",
            DomainLabel = "Tìm nguồn, Hải quan & Kho vận",
            RoleSummary = "Phân tích dòng vốn vĩ mô 10 năm, biến động tỷ giá CNY/USD/VND và tín hiệu thị trường đa vùng.",
            LiveUrl = "https://macroflowatlas.onrender.com",
            HealthPath = "/api/v1/health",
            SupportsDirectSync = false
        },

        // 2. Bán hàng, Đại lý & Showroom (5 apps)
        new()
        {
            Key = "minihtc",
            Name = "MiniHTC",
            Domain = "sales_distribution",
            DomainLabel = "Bán hàng, Đại lý & Showroom",
            RoleSummary = "Hệ thống quản trị bán hàng lõi doanh nghiệp (7 phân hệ, 952 màn hình nghiệp vụ từ báo giá đến bàn giao).",
            LiveUrl = "https://minihtc-vbx1.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = true
        },
        new()
        {
            Key = "minidms",
            Name = "MiniDMS",
            Domain = "sales_distribution",
            DomainLabel = "Bán hàng, Đại lý & Showroom",
            RoleSummary = "Quản trị hệ thống phân phối & đại lý đa cấp theo luồng SOR / DC / VIN / LXX và chỉ tiêu tồn kho đại lý.",
            LiveUrl = "https://minidms-v2.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minisales",
            Name = "MiniSales",
            Domain = "sales_distribution",
            DomainLabel = "Bán hàng, Đại lý & Showroom",
            RoleSummary = "Quản lý đơn hàng bán lẻ/B2B, phiếu đặt cọc, giữ hàng và theo dõi tiến độ bàn giao.",
            LiveUrl = "https://minisales-v2.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minishowroom",
            Name = "MiniShowroom",
            Domain = "sales_distribution",
            DomainLabel = "Bán hàng, Đại lý & Showroom",
            RoleSummary = "Trải nghiệm Showroom 360°, đặt lịch xem mẫu / lái thử và chuyển đổi lead trực tiếp sang đơn đặt cọc.",
            LiveUrl = "https://minishowroom-b4f4.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minipromo",
            Name = "MiniPromo",
            Domain = "sales_distribution",
            DomainLabel = "Bán hàng, Đại lý & Showroom",
            RoleSummary = "Quản lý chương trình khuyến mãi, mã giảm giá, chiết khấu thương mại tuân thủ NĐ 81/2018/NĐ-CP.",
            LiveUrl = "https://minipromo.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },

        // 3. Dịch vụ Sau bán, Phụ tùng & Bảo hiểm (6 apps)
        new()
        {
            Key = "miniservice",
            Name = "MiniService",
            Domain = "aftersales_warranty",
            DomainLabel = "Dịch vụ Sau bán, Phụ tùng & Bảo hiểm",
            RoleSummary = "Lệnh sửa chữa đa dòng RO (Công việc + Phụ tùng -> FNS), bảo hành NPP/Hãng và quyết toán sau bán.",
            LiveUrl = "https://miniservice-ev12.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = true
        },
        new()
        {
            Key = "minibooking",
            Name = "MiniBooking",
            Domain = "aftersales_warranty",
            DomainLabel = "Dịch vụ Sau bán, Phụ tùng & Bảo hiểm",
            RoleSummary = "Đặt lịch hẹn xưởng dịch vụ, điều phối khoang sửa chữa và nhắc lịch bảo dưỡng định kỳ.",
            LiveUrl = "https://minibooking-v2.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "miniparts",
            Name = "MiniParts",
            Domain = "aftersales_warranty",
            DomainLabel = "Dịch vụ Sau bán, Phụ tùng & Bảo hiểm",
            RoleSummary = "Kho phụ tùng thay thế, cấp phát linh kiện theo lệnh RO và luân chuyển phụ tùng giữa các trạm dịch vụ.",
            LiveUrl = "https://miniparts-yzv3.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minivehicle",
            Name = "MiniVehicle",
            Domain = "aftersales_warranty",
            DomainLabel = "Dịch vụ Sau bán, Phụ tùng & Bảo hiểm",
            RoleSummary = "Hồ sơ tài sản / số khung VIN / số serial thiết bị xuyên suốt vòng đời sử dụng và lịch sử sửa chữa.",
            LiveUrl = "https://minivehicle-x8ln.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "miniinsurance",
            Name = "MiniInsurance",
            Domain = "aftersales_warranty",
            DomainLabel = "Dịch vụ Sau bán, Phụ tùng & Bảo hiểm",
            RoleSummary = "Tiếp nhận hồ sơ tổn thất, giám định bồi thường bảo hiểm vật chất và đối soát chi trả công ty bảo hiểm.",
            LiveUrl = "https://miniinsurance-n1vy.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minimobile",
            Name = "MiniMobile",
            Domain = "aftersales_warranty",
            DomainLabel = "Dịch vụ Sau bán, Phụ tùng & Bảo hiểm",
            RoleSummary = "Ứng dụng di động dành cho khách hàng & KTV: đặt lịch xưởng, theo dõi tiến độ RO và nhận thông báo bàn giao.",
            LiveUrl = "https://minimobile-v2.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },

        // 4. Tài chính, Hóa đơn, Ký số & Kế toán (7 apps)
        new()
        {
            Key = "minicontract",
            Name = "MiniContract",
            Domain = "finance_tax_legal",
            DomainLabel = "Tài chính, Hóa đơn, Ký số & Kế toán",
            RoleSummary = "Quản lý hợp đồng ngoại thương Sales Contract, ủy thác nhập khẩu, booking KOC/Affiliate và hợp đồng B2B.",
            LiveUrl = "https://minicontract-512u.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = true
        },
        new()
        {
            Key = "minisign",
            Name = "MiniSign",
            Domain = "finance_tax_legal",
            DomainLabel = "Tài chính, Hóa đơn, Ký số & Kế toán",
            RoleSummary = "Dịch vụ ký số tập trung RSA/XAdES/OTP cho hợp đồng điện tử, chứng từ kho và hóa đơn điện tử.",
            LiveUrl = "https://minisign.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minipay",
            Name = "MiniPay",
            Domain = "finance_tax_legal",
            DomainLabel = "Tài chính, Hóa đơn, Ký số & Kế toán",
            RoleSummary = "Cổng thu hộ không tiền mặt VietQR / VNPay / MoMo đảm bảo điều kiện khấu trừ VAT đầu vào.",
            LiveUrl = "https://minipay-yvvf.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minireconcile",
            Name = "MiniReconcile",
            Domain = "finance_tax_legal",
            DomainLabel = "Tài chính, Hóa đơn, Ký số & Kế toán",
            RoleSummary = "Đối soát tự động sao kê ngân hàng, tiền giải ngân sàn TMĐT (Shopee/TikTok) và đối soát cước COD.",
            LiveUrl = "https://minireconcile-v2.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "qinvoicelite",
            Name = "QinvoiceLite",
            Domain = "finance_tax_legal",
            DomainLabel = "Tài chính, Hóa đơn, Ký số & Kế toán",
            RoleSummary = "Phát hành Hóa đơn điện tử TT 78 & NĐ 70/2025, hóa đơn máy tính tiền và hóa đơn điều chỉnh hoàn COD.",
            LiveUrl = "https://qinvoicelite.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = true
        },
        new()
        {
            Key = "minitvan",
            Name = "MiniTVAN",
            Domain = "finance_tax_legal",
            DomainLabel = "Tài chính, Hóa đơn, Ký số & Kế toán",
            RoleSummary = "Tổ chức truyền nhận dữ liệu Hóa đơn điện tử chuẩn thông điệp 202 trực tiếp tới Tổng cục Thuế.",
            LiveUrl = "https://minitvan.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "miniaccounting",
            Name = "MiniAccounting",
            Domain = "finance_tax_legal",
            DomainLabel = "Tài chính, Hóa đơn, Ký số & Kế toán",
            RoleSummary = "Sổ cái kế toán kép chuẩn TT 200 / TT 133 / TT 88, kết chuyển giá vốn, khấu trừ VAT TK 1331 và báo cáo P&L.",
            LiveUrl = "https://miniaccounting-ezw7.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = true
        },

        // 5. Khách hàng, CSKH & Loyalty (3 apps)
        new()
        {
            Key = "minicskh",
            Name = "MiniCSKH",
            Domain = "crm_loyalty",
            DomainLabel = "Khách hàng, CSKH & Loyalty",
            RoleSummary = "Hồ sơ khách hàng 360° tuân thủ NĐ 13/2023, chấm điểm chống bom COD và gọi khảo sát 24h/72h/MACE.",
            LiveUrl = "https://minicskh-2afa.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "miniloyalty",
            Name = "MiniLoyalty",
            Domain = "crm_loyalty",
            DomainLabel = "Khách hàng, CSKH & Loyalty",
            RoleSummary = "Chương trình tích điểm thành viên, nâng hạng VIP/B2B và phát hành voucher giữ chân khách mua lại.",
            LiveUrl = "https://miniloyalty-28im.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "mininotify",
            Name = "MiniNotify",
            Domain = "crm_loyalty",
            DomainLabel = "Khách hàng, CSKH & Loyalty",
            RoleSummary = "Động cơ gửi thông báo đa kênh ZNS, Email CSKH, SMS OTP và cảnh báo trạng thái đơn hàng/dịch vụ.",
            LiveUrl = "https://mininotify-take.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },

        // 6. Quản trị, Nhân sự & Hạ tầng (6 apps)
        new()
        {
            Key = "minisso",
            Name = "MiniSSO",
            Domain = "governance_infra",
            DomainLabel = "Quản trị, Nhân sự & Hạ tầng",
            RoleSummary = "Cổng định danh một cửa (OIDC / OAuth2 / RS256 JWKS) cấp phát token dùng chung toàn hệ sinh thái.",
            LiveUrl = "https://minisso-pw2f.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minirbac",
            Name = "MiniRBAC",
            Domain = "governance_infra",
            DomainLabel = "Quản trị, Nhân sự & Hạ tầng",
            RoleSummary = "Ma trận phân quyền theo vai trò (Công khai vs Quản trị, Sales, KTV, Kế toán) bảo vệ dữ liệu nhạy cảm.",
            LiveUrl = "https://minirbac-0tip.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minihr",
            Name = "MiniHR",
            Domain = "governance_infra",
            DomainLabel = "Quản trị, Nhân sự & Hạ tầng",
            RoleSummary = "Quản trị nhân sự, chấm công, tính hoa hồng Sales & KTV, thuế TNCN và BHXH theo Luật BHXH 2024.",
            LiveUrl = "https://minihr-yukw.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minigeo",
            Name = "MiniGeo",
            Domain = "governance_infra",
            DomainLabel = "Quản trị, Nhân sự & Hạ tầng",
            RoleSummary = "Bản đồ hành chính VN 2025, tọa độ tuyến vận chuyển TQ-VN, cửa khẩu và phân vùng phí vận tải.",
            LiveUrl = "https://minigeo.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "miniform",
            Name = "MiniForm",
            Domain = "governance_infra",
            DomainLabel = "Quản trị, Nhân sự & Hạ tầng",
            RoleSummary = "Thiết kế biểu mẫu động và luồng phê duyệt nội bộ (tạm ứng, chi phí nhập khẩu, chiết khấu đại lý).",
            LiveUrl = "https://miniform-v2.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        },
        new()
        {
            Key = "minigate",
            Name = "MiniGate",
            Domain = "governance_infra",
            DomainLabel = "Quản trị, Nhân sự & Hạ tầng",
            RoleSummary = "API Gateway định tuyến lưu lượng, giới hạn tốc độ (Rate Limiting) và quan sát sức khỏe 35 dịch vụ.",
            LiveUrl = "https://minigate-iskv.onrender.com",
            HealthPath = "/healthz",
            SupportsDirectSync = false
        }
    };

    private static readonly Dictionary<string, EcosystemAppDto> AppByKey =
        AppCatalog.ToDictionary(a => a.Key, StringComparer.OrdinalIgnoreCase);

    private static BusinessCaseStepDto Step(int order, string appKey, string roleInCase, string actionHint)
    {
        var app = AppByKey[appKey];
        return new BusinessCaseStepDto
        {
            StepOrder = order,
            AppKey = app.Key,
            AppName = app.Name,
            RoleInCase = roleInCase,
            LiveUrl = app.LiveUrl,
            ActionHint = actionHint
        };
    }

    public EcosystemBlueprintResponse GetBlueprint()
    {
        var domains = DomainCatalog.Select(d => new EcosystemDomainSummaryDto
        {
            Key = d.Key,
            Label = d.Label,
            Description = d.Description,
            AppCount = AppCatalog.Count(a => a.Domain == d.Key)
        }).ToList();

        var cases = new List<BusinessCaseDto>
        {
            // PILLAR 1: TMĐT & Nhập khẩu (CASE-01 .. CASE-04)
            new()
            {
                CaseCode = "CASE-01",
                Pillar = "TMĐT & Nhập khẩu",
                Title = "Nhập khẩu chính ngạch TQ-VN hưởng C/O Form E (0%), truy xuất KDE/CTE & nhập kho MiniWMS",
                Trigger = "Tạo lô hàng nhập khẩu mới từ xưởng 1688/Quảng Đông trên PersonalOpsHub",
                Summary = "Chuẩn hóa toàn bộ chuỗi từ đặt hàng xưởng TQ, theo dõi GPS qua cửa khẩu Hữu Nghị, phát hành C/O Form E đưa thuế NK về 0%, ghi nhận sự kiện CTE, nhập kho PNK và dán tem nhãn phụ + QR MiniStamp.",
                LegalAndTaxRule = "Hiệp định ACFTA (C/O Form E => Thuế NK 0% thay vì 10–15%); Nghị định 43/2017 & NĐ 111/2021 (Bắt buộc nhãn phụ tiếng Việt trước khi lưu thông).",
                AccountingNote = "Hạch toán giá CIF & cước vào TK 156; Thuế GTGT hàng nhập khẩu 8–10% ghi nhận vào TK 1331 (Công ty được khấu trừ) hoặc TK 156 (HKD).",
                RelatedPlaybookCodes = new() { "PB-CUSTOMS-03", "PB-WARRANTY-06" },
                AppChain = new()
                {
                    Step(1, "personalopshub", "Lập lô hàng & tính Landed Cost", "Tạo BatchCode, gán HS Code và tính dự toán CIF + Thuế NK"),
                    Step(2, "minigeo", "Theo dõi tọa độ vận tải TQ-VN", "Cập nhật chặng xưởng TQ -> Cửa khẩu -> Kho VN"),
                    Step(3, "miniorigin", "Xác nhận lô C/O Form E & KDE", "Đồng bộ thông tin lô hàng & chứng nhận xuất xứ Form E"),
                    Step(4, "minitrace", "Ghi nhận sự kiện truy xuất CTE", "Lưu vết mốc thông quan hải quan & kiểm định chất lượng"),
                    Step(5, "miniwms", "Lập Phiếu nhập kho (PNK)", "Ghi tăng tồn kho khả dụng theo số thực nhận tại kho Thủ Đức/Long Biên"),
                    Step(6, "ministamp", "Cấp dải tem QR chống giả", "Phát hành batch tem QR gắn kèm nhãn phụ NĐ 43")
                }
            },
            new()
            {
                CaseCode = "CASE-02",
                Pillar = "TMĐT & Nhập khẩu",
                Title = "Bán lẻ đa sàn Shopee/TikTok Shop — Khấu trừ tại nguồn NĐ 117/2025 & HĐĐT Máy tính tiền NĐ 70/2025",
                Trigger = "Đơn hàng TMĐT giao thành công và sàn chuẩn bị giải ngân về ví",
                Summary = "Phân tách rạch ròi thuế suất bán hàng hóa (1.5%) vs Affiliate (7%), tự động phát hành hóa đơn điện tử máy tính tiền khi chạm ngưỡng >= 1 tỷ/năm và đối soát tiền ví sàn về tài khoản ngân hàng.",
                LegalAndTaxRule = "NĐ 141/2026 (Miễn thuế <= 1 tỷ/năm); NĐ 117/2025 (Sàn khấu trừ 1.5% hàng hóa / 7% dịch vụ); NĐ 70/2025 (Bắt buộc HĐĐT máy tính tiền từ >= 1 tỷ/năm).",
                AccountingNote = "Ghi nhận doanh thu TK 511 & VAT đầu ra TK 33311; đối trừ phí sàn, cước vận chuyển và tiền thuế sàn đã khấu trừ thay vào TK 641 / TK 333.",
                RelatedPlaybookCodes = new() { "PB-TAX-01", "PB-TAX-02", "PB-PAY-11" },
                AppChain = new()
                {
                    Step(1, "personalopshub", "Mô phỏng 7 chế độ thuế 2026", "So sánh Cá nhân <=1 tỷ, HKD 1.5%, HKD Lợi nhuận 15%/17% và Công ty 15%/17%/20%"),
                    Step(2, "minipricing", "Chốt giá bán & biên lãi sàn", "Cài đặt giá bán lẻ bù đủ phí sàn 10–14% và tỷ lệ hoàn COD"),
                    Step(3, "minisales", "Tổng hợp đơn hàng đa kênh", "Đồng bộ đơn thành công từ Shopee, TikTok Shop và đơn trực tiếp"),
                    Step(4, "minipay", "Thu hộ thanh toán không tiền mặt", "Ghi nhận giao dịch VietQR/VNPay/ví điện tử"),
                    Step(5, "qinvoicelite", "Xuất HĐĐT Máy tính tiền", "Phát hành hóa đơn theo thời điểm bàn giao"),
                    Step(6, "minireconcile", "Đối soát sao kê & ví sàn", "Khớp tiền sàn giải ngân sau khi trừ phí sàn và thuế NĐ 117/2025"),
                    Step(7, "miniaccounting", "Khóa sổ doanh thu & thuế", "Kết chuyển lãi lỗ thực từng lô hàng")
                }
            },
            new()
            {
                CaseCode = "CASE-03",
                Pillar = "TMĐT & Nhập khẩu",
                Title = "Hạch toán kép 7 bút toán khép kín, khấu trừ VAT nhập khẩu TK 1331 & Thuế Nhà thầu Ads (FCT 10%)",
                Trigger = "Lô hàng bước sang Chặng 7 (Chốt sổ kế toán & kê khai thuế kỳ)",
                Summary = "Kết nối trực tiếp 7 dòng định khoản cân đối Nợ/Có của từng lô hàng từ PersonalOpsHub sang MiniAccounting, xử lý hóa đơn đầu vào không tiền mặt và kê khai thuế nhà thầu nước ngoài 5% GTGT + 5% TNDN cho chi phí Ads Meta/TikTok.",
                LegalAndTaxRule = "TT 133/2016 & TT 200/2014 (Kế toán doanh nghiệp) vs TT 88/2021 (HKD); TT 103/2014 (FCT 5% GTGT + 5% TNDN); Luật Thuế GTGT 2025/2026 (Bắt buộc thanh toán không tiền mặt để khấu trừ VAT).",
                AccountingNote = "7 bút toán: TK 156/331 -> TK 156/3333 -> TK 1331/33312 -> TK 333/112 -> TK 112/511,33311 -> TK 632,641/156,112 -> TK 8211/3334.",
                RelatedPlaybookCodes = new() { "PB-ACCOUNTING-04", "PB-PAY-11" },
                AppChain = new()
                {
                    Step(1, "personalopshub", "Sinh 7 bút toán kép lô hàng", "Tạo bộ 7 dòng Nợ/Có cân đối kèm cảnh báo FCT 10% Ads"),
                    Step(2, "minireconcile", "Xác minh chứng từ thanh toán NH", "Đảm bảo 100% hóa đơn dịch vụ logistics & Ads trả qua tài khoản công ty"),
                    Step(3, "qinvoicelite", "Tổng hợp bảng kê hóa đơn đầu ra", "Khớp số liệu doanh thu TK 511 và thuế GTGT phải nộp TK 33311"),
                    Step(4, "minitvan", "Xác nhận truyền nhận Tổng cục Thuế", "Kiểm tra thông điệp 202 đã cấp mã CQT hợp lệ"),
                    Step(5, "miniaccounting", "Ghi sổ cái & lên BCTC P&L", "Đẩy 7 bút toán qua POST /api/v1/entries và chốt lãi sau thuế")
                }
            },
            new()
            {
                CaseCode = "CASE-04",
                Pillar = "TMĐT & Nhập khẩu",
                Title = "Xử lý hoàn đơn COD, nhập lại kho MiniWMS & phát hành Hóa đơn điều chỉnh giảm (NĐ 70/2025)",
                Trigger = "Đơn hàng COD giao thất bại quay đầu về kho sau khi đã xuất kho/hóa đơn",
                Summary = "Kiểm soát thiệt hại cước 2 chiều (28.000đ/đơn hoàn), đối chiếu tem QR MiniStamp chống tráo hàng khi hoàn về, lập phiếu HOÀN COD NHẬP LẠI tăng tồn kho khả dụng và xuất hóa đơn điều chỉnh giảm đúng chuẩn NĐ 70/2025.",
                LegalAndTaxRule = "Điều 19 NĐ 123/2020 & NĐ 70/2025 (Quy trình lập hóa đơn điều chỉnh/thay thế khi trả lại hàng, không tự ý xóa bỏ trái phép).",
                AccountingNote = "Ghi nhận giảm trừ doanh thu TK 5213 (hoặc điều chỉnh TK 511/33311), hoàn nhập giá vốn TK 156/632 và ghi nhận cước hoàn vào TK 641.",
                RelatedPlaybookCodes = new() { "PB-INVOICE-07", "PB-CUSTOMER-08" },
                AppChain = new()
                {
                    Step(1, "miniwms", "Lập phiếu HOÀN COD NHẬP LẠI", "Kiểm đếm hàng hoàn và cộng lại tồn kho khả dụng"),
                    Step(2, "minicskh", "Phân tích tỷ lệ hoàn & chấm điểm rủi ro", "Đánh dấu vùng/SĐT rủi ro bom hàng để xác nhận trước khi gửi"),
                    Step(3, "qinvoicelite", "Lập Hóa đơn điều chỉnh giảm", "Xuất hóa đơn điều chỉnh khớp số lượng thực hoàn theo NĐ 70/2025"),
                    Step(4, "minitvan", "Gửi thông điệp điều chỉnh tới CQT", "Truyền nhận hóa đơn điều chỉnh qua TVAN"),
                    Step(5, "miniaccounting", "Hạch toán giảm doanh thu & cước hoàn", "Cập nhật lại P&L thực nhận tránh lãi ảo trên sổ sách")
                }
            },

            // PILLAR 2: Bán hàng & Dịch vụ sau bán (CASE-05 .. CASE-09)
            new()
            {
                CaseCode = "CASE-05",
                Pillar = "Bán hàng & Dịch vụ sau bán",
                Title = "Vận hành hệ thống bán hàng lõi (MiniHTC) & Phân phối Đại lý SOR/DC/VIN/LXX (MiniDMS)",
                Trigger = "Phân bổ lô hàng nhập khẩu từ kho tổng xuống mạng lưới đại lý và kênh bán lẻ",
                Summary = "Chuẩn hóa danh mục sản phẩm trên MiniPIM, thiết lập bảng giá và chiết khấu khuyến mãi trên MiniPricing/MiniPromo, điều phối đơn phân phối đại lý theo quy trình SOR/DC/VIN/LXX trên MiniDMS và ghi nhận doanh thu lõi qua MiniHTC.",
                LegalAndTaxRule = "Luật Thương mại 2005 (Hợp đồng đại lý & mua bán hàng hóa); Nghị định 81/2018/NĐ-CP (Hạn mức và đăng ký chương trình khuyến mãi).",
                AccountingNote = "Phân tách chiết khấu thương mại giảm trừ doanh thu (TK 5211) và hàng khuyến mãi không thu tiền xuất hóa đơn giá tính thuế theo quy định.",
                RelatedPlaybookCodes = new() { "PB-SALES-09", "PB-INVOICE-07" },
                AppChain = new()
                {
                    Step(1, "minipim", "Chuẩn hóa SKU & thông số kỹ thuật", "Đồng bộ mã sản phẩm, cấu hình, biến thể màu/phiên bản"),
                    Step(2, "minipricing", "Thiết lập bảng giá bán buôn & bán lẻ", "Tính biên lãi an toàn theo giá vốn Landed Cost"),
                    Step(3, "minipromo", "Cấu hình khuyến mãi NĐ 81/2018", "Áp dụng chiết khấu bậc thang hoặc voucher chiến dịch"),
                    Step(4, "minihtc", "Xử lý đơn hàng lõi 7 phân hệ", "Đồng bộ đơn hàng bán lẻ/hệ thống từ báo giá đến giao hàng"),
                    Step(5, "minidms", "Điều phối luồng SOR/DC/VIN/LXX đại lý", "Cấp hạn mức và theo dõi phân bổ hàng xuống các đại lý cấp 1–2"),
                    Step(6, "qinvoicelite", "Xuất hóa đơn GTGT phân phối", "Phát hành hóa đơn điện tử đúng thời điểm chuyển giao quyền sở hữu")
                }
            },
            new()
            {
                CaseCode = "CASE-06",
                Pillar = "Bán hàng & Dịch vụ sau bán",
                Title = "Trải nghiệm Showroom 360°, đặt cọc đơn hàng & bàn giao xuất hóa đơn thời điểm chuyển giao",
                Trigger = "Khách hàng xem mẫu trên Showroom 360° / đặt lịch lái thử và chốt cọc mua hàng",
                Summary = "Kết nối phễu từ trải nghiệm trực tuyến MiniShowroom sang phiếu đặt cọc MiniSales, thu tiền cọc không tiền mặt qua MiniPay, ký biên bản bàn giao điện tử qua MiniSign và xuất hóa đơn bàn giao ngay qua QinvoiceLite.",
                LegalAndTaxRule = "Nghị định 70/2025/NĐ-CP (Thời điểm lập hóa đơn là thời điểm chuyển giao quyền sở hữu hoặc hoàn tất bàn giao); Luật Giao dịch điện tử 2023.",
                AccountingNote = "Tiền đặt cọc ghi nhận tạm vào TK 131 (dư Có) hoặc TK 3387; chỉ kết chuyển doanh thu TK 511 & xuất hóa đơn khi ký biên bản bàn giao chính thức.",
                RelatedPlaybookCodes = new() { "PB-SALES-09", "PB-PAY-11" },
                AppChain = new()
                {
                    Step(1, "minishowroom", "Trải nghiệm sản phẩm 360° & đăng ký thử", "Thu thập lead đặt lịch xem mẫu trực tiếp tại showroom"),
                    Step(2, "minisales", "Tạo đơn hàng & phiếu giữ chỗ/đặt cọc", "Khóa tồn kho cho khách hàng theo mã đơn cọc"),
                    Step(3, "minipay", "Thanh toán tiền cọc & tất toán VietQR", "Thu hộ tự động qua QR động gắn mã đơn hàng"),
                    Step(4, "minisign", "Ký số biên bản bàn giao tài sản", "Xác thực chữ ký số / OTP bàn giao điện tử hợp pháp"),
                    Step(5, "qinvoicelite", "Xuất hóa đơn tại thời điểm bàn giao", "Phát hành hóa đơn điện tử chuẩn NĐ 70/2025"),
                    Step(6, "miniaccounting", "Tất toán công nợ TK 131 & ghi doanh thu", "Khép kín sổ kế toán từ tiền cọc đến doanh thu thuần")
                }
            },
            new()
            {
                CaseCode = "CASE-07",
                Pillar = "Bán hàng & Dịch vụ sau bán",
                Title = "Đặt lịch xưởng dịch vụ & Lệnh sửa chữa đa dòng RO (Công việc + Phụ tùng -> FNS)",
                Trigger = "Khách hàng đặt lịch bảo dưỡng/sửa chữa qua MiniBooking hoặc MiniMobile",
                Summary = "Quản lý trọn vẹn quy trình dịch vụ sau bán: khách đặt lịch hẹn, cố vấn dịch vụ mở hồ sơ thiết bị/VIN trên MiniVehicle, xuất phụ tùng từ MiniParts, chạy lệnh sửa chữa đa dòng RO (tiền công + phụ tùng) tới trạng thái hoàn tất FNS trên MiniService và xuất hóa đơn.",
                LegalAndTaxRule = "Luật Bảo vệ Quyền lợi Người tiêu dùng 2023 (Minh bạch báo giá công việc và phụ tùng trước khi sửa chữa); NĐ 70/2025 (Xuất hóa đơn ngay khi hoàn thành dịch vụ).",
                AccountingNote = "Phân tách doanh thu dịch vụ sửa chữa và doanh thu phụ tùng thay thế trên TK 511; xuất kho phụ tùng theo lệnh RO ghi Có TK 156 / Nợ TK 632.",
                RelatedPlaybookCodes = new() { "PB-SERVICE-10", "PB-INVOICE-07" },
                AppChain = new()
                {
                    Step(1, "minimobile", "Khách hàng đặt hẹn trên ứng dụng", "Chọn hạng mục dịch vụ và khung giờ trống"),
                    Step(2, "minibooking", "Điều phối khoang xưởng & KTV", "Xác nhận lịch hẹn và phân công cố vấn dịch vụ"),
                    Step(3, "minivehicle", "Tra cứu hồ sơ VIN / Serial thiết bị", "Kiểm tra lịch sử bảo dưỡng và hạn bảo hành hiện tại"),
                    Step(4, "miniparts", "Xuất kho phụ tùng theo lệnh RO", "Giữ và cấp phát linh kiện chính hãng cho KTV"),
                    Step(5, "miniservice", "Xử lý lệnh RO đa dòng tới FNS", "Tính tổng Công việc + Phụ tùng, kiểm tra chất lượng QC và chốt FNS"),
                    Step(6, "qinvoicelite", "Xuất hóa đơn dịch vụ & phụ tùng", "Phát hành HĐĐT tách rõ dòng nhân công và vật tư")
                }
            },
            new()
            {
                CaseCode = "CASE-08",
                Pillar = "Bán hàng & Dịch vụ sau bán",
                Title = "Bảo hành NPP/Hãng, trích lập dự phòng bảo hành TK 352 & truy xuất tem phụ tùng",
                Trigger = "Phát sinh lỗi kỹ thuật trong thời hạn bảo hành hoặc yêu cầu bồi hoàn từ Nhà sản xuất",
                Summary = "Đối chiếu tem QR kích hoạt bảo hành trên MiniStamp, xử lý thay thế phụ tùng bảo hành miễn phí cho khách hàng qua MiniService/MiniParts, tổng hợp hồ sơ claim gửi NPP/Hãng và hạch toán dự phòng bảo hành sản phẩm trên TK 352.",
                LegalAndTaxRule = "Điều 28–31 Luật Bảo vệ Quyền lợi NTD 2023 (19/2023/QH15: Nghĩa vụ bảo hành, đổi mới sản phẩm lỗi và cung cấp linh kiện thay thế); TT 200/133 (TK 3521 Dự phòng bảo hành).",
                AccountingNote = "Định kỳ trích lập dự phòng bảo hành Nợ TK 641 / Có TK 3521; khi phát sinh chi phí sửa chữa bảo hành thực tế ghi Nợ TK 3521 / Có TK 156, 112, 334.",
                RelatedPlaybookCodes = new() { "PB-WARRANTY-06", "PB-SERVICE-10" },
                AppChain = new()
                {
                    Step(1, "ministamp", "Xác thực tem QR & ngày kích hoạt", "Kiểm tra sản phẩm chính hãng và thời hạn bảo hành còn hiệu lực"),
                    Step(2, "miniparts", "Cấp phụ tùng bảo hành & thu hồi xác lỗi", "Quản lý linh kiện thay thế và hoàn trả xác lỗi về hãng"),
                    Step(3, "miniservice", "Lập phiếu bảo hành & claim NPP/Hãng", "Tạo lệnh RO bảo hành (giá thu khách = 0đ) và hồ sơ đối trừ NPP"),
                    Step(4, "miniaccounting", "Hạch toán dự phòng TK 3521", "Ghi nhận chi phí bảo hành thực tế và hoàn nhập/trích bổ sung TK 3521"),
                    Step(5, "minicskh", "Theo dõi tỷ lệ lỗi theo từng xưởng", "Cảnh báo chất lượng nếu tỷ lệ bảo hành vượt ngưỡng cho phép")
                }
            },
            new()
            {
                CaseCode = "CASE-09",
                Pillar = "Bán hàng & Dịch vụ sau bán",
                Title = "Giám định bồi thường bảo hiểm vật chất & CSKH sau dịch vụ 24h/72h/MACE + tích điểm Loyalty",
                Trigger = "Phát sinh hồ sơ tổn thất bảo hiểm vật chất hoặc hoàn tất bàn giao dịch vụ xưởng",
                Summary = "Tiếp nhận hồ sơ tổn thất bảo hiểm trên MiniInsurance, liên kết định giá sửa chữa từ lệnh RO MiniService, sau khi bàn giao tự động kích hoạt quy trình CSKH 24h/72h/khảo sát MACE trên MiniCSKH, cộng điểm MiniLoyalty và gửi ZNS cảm ơn qua MiniNotify.",
                LegalAndTaxRule = "Luật Kinh doanh Bảo hiểm 2022 (08/2022/QH15: Nguyên tắc giám định, bồi thường minh bạch); NĐ 13/2023 (Xin đồng ý khi gửi khảo sát ZNS/SMS).",
                AccountingNote = "Doanh thu sửa chữa bảo hiểm chi trả xuất hóa đơn cho công ty bảo hiểm (hoặc khách hàng theo điều khoản miễn thường) và đối trừ công nợ TK 131.",
                RelatedPlaybookCodes = new() { "PB-SERVICE-10", "PB-CUSTOMER-08" },
                AppChain = new()
                {
                    Step(1, "minivehicle", "Kiểm tra hợp đồng & lịch sử tài sản", "Xác định phạm vi bảo hiểm vật chất và hiện trạng trước tổn thất"),
                    Step(2, "miniinsurance", "Lập hồ sơ giám định bồi thường", "Đính kèm ảnh hiện trường, biên bản giám định và tỷ lệ khấu trừ"),
                    Step(3, "miniservice", "Thực hiện sửa chữa & nghiệm thu RO", "Hoàn tất lệnh sửa chữa theo hạng mục đã được bảo hiểm duyệt"),
                    Step(4, "minicskh", "Gọi nhắc & khảo sát 24h / 72h / MACE", "Đo lường chỉ số hài lòng khách hàng sau dịch vụ"),
                    Step(5, "miniloyalty", "Cộng điểm thành viên & hạng thẻ", "Tự động quy đổi điểm thưởng theo doanh số dịch vụ thực chi"),
                    Step(6, "mininotify", "Gửi ZNS / Email hóa đơn & thẻ điểm", "Thông báo tự động lịch bảo dưỡng kế tiếp cho khách")
                }
            },

            // PILLAR 3: B2B, CSKH & Quản trị (CASE-10 .. CASE-14)
            new()
            {
                CaseCode = "CASE-10",
                Pillar = "B2B, CSKH & Quản trị",
                Title = "Hợp đồng B2B / Ủy thác nhập khẩu, Ký số XAdES & Thanh toán không tiền mặt",
                Trigger = "Khách hàng doanh nghiệp đặt lô quà tặng/thiết bị B2B hoặc ký ủy thác nhập khẩu",
                Summary = "Soạn thảo hợp đồng kinh tế B2B chuẩn hóa trên MiniContract, thực hiện ký số tập trung XAdES/OTP trên MiniSign, thanh toán chuyển khoản không tiền mặt qua MiniPay, xuất kho giao hàng MiniWMS và phát hành hóa đơn VAT QinvoiceLite.",
                LegalAndTaxRule = "Bộ luật Dân sự 2015 & Luật Thương mại 2005; Luật Giao dịch điện tử 2023 (20/2023/QH15 công nhận giá trị pháp lý chữ ký số); Luật Thuế GTGT 2025/2026 (Không tiền mặt để khấu trừ VAT).",
                AccountingNote = "Theo dõi công nợ phải thu B2B chi tiết theo từng hợp đồng trên TK 131; chi phí giao hàng & quà tặng ghi nhận đúng chứng từ để tính chi phí được trừ TNDN.",
                RelatedPlaybookCodes = new() { "PB-CONTRACT-05", "PB-PAY-11" },
                AppChain = new()
                {
                    Step(1, "minicontract", "Khởi tạo hợp đồng B2B / Ủy thác", "Áp dụng mẫu hợp đồng kèm điều khoản nghiệm thu và bảo hành 1 đổi 1"),
                    Step(2, "minisign", "Ký số tập trung RSA/XAdES/OTP", "Hoàn tất ký điện tử hai bên có dấu thời gian hợp lệ"),
                    Step(3, "minipay", "Thanh toán chuyển khoản không tiền mặt", "Đối soát thanh toán qua tài khoản ngân hàng công ty"),
                    Step(4, "miniwms", "Xuất kho giao hàng theo biên bản", "Lập phiếu xuất kho PXK khớp số lượng nghiệm thu"),
                    Step(5, "qinvoicelite", "Xuất hóa đơn GTGT B2B (8% / 10%)", "Phát hành hóa đơn điện tử kèm MST doanh nghiệp mua"),
                    Step(6, "miniaccounting", "Ghi nhận doanh thu & tất toán TK 131", "Khép sổ công nợ và tính TNDN 15%/17%/20%")
                }
            },
            new()
            {
                CaseCode = "CASE-11",
                Pillar = "B2B, CSKH & Quản trị",
                Title = "Booking KOC / Affiliate đa kênh — Khấu trừ 10% TNCN vãng lai & phân biệt thuế dịch vụ 7%",
                Trigger = "Triển khai chiến dịch booking KOC quay video review hoặc chi trả hoa hồng tiếp thị liên kết",
                Summary = "Quản lý chiến dịch ưu đãi/mã KOC trên MiniPromo, ký hợp đồng dịch vụ với KOC cá nhân trên MiniContract, tự động giữ lại 10% thuế TNCN đối với khoản chi >= 2 triệu đồng/lần khi thanh toán qua MiniPay, đối soát hiệu quả và hạch toán vào MiniAccounting.",
                LegalAndTaxRule = "Điều 25 Thông tư 111/2013/TT-BTC (Bắt buộc khấu trừ 10% TNCN với thu nhập vãng lai >= 2.000.000đ/lần cho cá nhân không có ĐKKD); TT 40/2021 & NĐ 117/2025 (Affiliate 7%).",
                AccountingNote = "Hạch toán chi phí booking/hoa hồng vào TK 641 (Có TK 3335 số thuế TNCN 10% giữ lại nộp thay, Có TK 112 số tiền 90% thực trả KOC) kèm chứng từ khấu trừ TNCN.",
                RelatedPlaybookCodes = new() { "PB-CONTRACT-05", "PB-TAX-02" },
                AppChain = new()
                {
                    Step(1, "minipromo", "Cấp mã theo dõi & hoa hồng KOC", "Gắn mã tracking chiến dịch theo từng SKU chủ lực"),
                    Step(2, "minicontract", "Ký hợp đồng dịch vụ KOC / Affiliate", "Ghi rõ đơn giá trước thuế và điều khoản khấu trừ 10% TNCN"),
                    Step(3, "minipay", "Chi trả 90% qua chuyển khoản NH", "Tự động tính phần giữ lại 10% TNCN cho khoản chi >= 2 triệu"),
                    Step(4, "minireconcile", "Đối soát đơn hàng từ link Affiliate", "Loại trừ các đơn hoàn hủy COD trước khi chốt hoa hồng"),
                    Step(5, "miniaccounting", "Kê khai TK 3335 & chứng từ khấu trừ", "Đưa chi phí KOC vào chi phí bán hàng hợp lý TK 641")
                }
            },
            new()
            {
                CaseCode = "CASE-12",
                Pillar = "B2B, CSKH & Quản trị",
                Title = "CSKH 360° tuân thủ bảo vệ dữ liệu cá nhân NĐ 13/2023, chống bom COD & giữ chân khách VIP",
                Trigger = "Khách hàng phát sinh tương tác đa kênh hoặc đăng ký thành viên mới",
                Summary = "Thu thập tối thiểu và phân quyền bảo vệ dữ liệu cá nhân chuẩn NĐ 13/2023 thông qua MiniRBAC & MiniCSKH, chấm điểm rủi ro bom hàng COD trước khi đóng gói, nuôi dưỡng nhóm VIP/B2B bằng điểm thưởng MiniLoyalty và gửi thông báo có sự đồng ý qua MiniNotify.",
                LegalAndTaxRule = "Nghị định 13/2023/NĐ-CP (Bảo vệ dữ liệu cá nhân: thu thập có mục đích, không lộ lọt/mua bán dữ liệu); Luật An toàn thông tin mạng; Luật Bảo vệ NTD 2023.",
                AccountingNote = "Giảm tỷ lệ hoàn COD giúp tiết kiệm trực tiếp 28.000đ/đơn hoàn (TK 641) và giảm chi phí Ads tìm khách mới nhờ doanh số tái mua từ nhóm VIP.",
                RelatedPlaybookCodes = new() { "PB-CUSTOMER-08", "PB-GOV-12" },
                AppChain = new()
                {
                    Step(1, "minicskh", "Quản trị hồ sơ 360° & chấm điểm COD", "Lọc đơn COD rủi ro cao và gắn nhãn khách VIP/B2B"),
                    Step(2, "miniloyalty", "Vận hành hạng thẻ & ưu đãi tái mua", "Tăng vòng đời khách hàng với chi phí Ads gần 0đ"),
                    Step(3, "mininotify", "Gửi ZNS / Email đúng cơ chế opt-in", "Cho phép khách hủy đăng ký (Unsubscribe) tức thì"),
                    Step(4, "miniform", "Lưu trữ phiếu đồng ý xử lý dữ liệu", "Ghi nhận log đồng ý theo chuẩn NĐ 13/2023"),
                    Step(5, "minirbac", "Giới hạn quyền xem & xuất SĐT/Email", "Ẩn dữ liệu nhạy cảm trên giao diện công khai, chỉ Admin được xuất")
                }
            },
            new()
            {
                CaseCode = "CASE-13",
                Pillar = "B2B, CSKH & Quản trị",
                Title = "Quản trị Nhân sự, tính hoa hồng Sales & KTV, BHXH 2024 & luồng phê duyệt biểu mẫu",
                Trigger = "Kỳ tính lương, thưởng hoa hồng doanh số hàng tháng hoặc nhân sự đề xuất duyệt chi",
                Summary = "Đồng bộ doanh số bán hàng / lệnh sửa chữa hoàn tất để tính hoa hồng Sales & KTV trên MiniHR, áp dụng quy định đóng BHXH bắt buộc theo Luật BHXH 2024, số hóa đề xuất tạm ứng/phê duyệt trên MiniForm và kiểm soát truy cập qua MiniSSO + MiniRBAC.",
                LegalAndTaxRule = "Bộ luật Lao động 2019; Luật Bảo hiểm xã hội 2024 (41/2024/QH15 hiệu lực 01/07/2025); NĐ 13/2023 về bảo vệ dữ liệu hồ sơ nhân sự.",
                AccountingNote = "Hạch toán chi phí lương, hoa hồng và các khoản trích theo lương (BHXH, BHYT, BHTN, KPCĐ) vào TK 641/642 và TK 334 / TK 338.",
                RelatedPlaybookCodes = new() { "PB-GOV-12", "PB-ACCOUNTING-04" },
                AppChain = new()
                {
                    Step(1, "minihr", "Tính lương, hoa hồng Sales/KTV & BHXH", "Tổng hợp KPI theo đơn thành công và tuân thủ Luật BHXH 2024"),
                    Step(2, "miniform", "Chạy quy trình phê duyệt chi phí/tạm ứng", "Duyệt đề xuất mua hàng, tiếp khách, hoa hồng nhiều cấp"),
                    Step(3, "minisso", "Xác thực nhân viên một cửa OIDC/RS256", "Đăng nhập tập trung không phải nhớ nhiều mật khẩu"),
                    Step(4, "minirbac", "Phân quyền phòng ban Nhân sự / Kế toán", "Tách bạch quyền xem bảng lương và dữ liệu vận hành"),
                    Step(5, "miniaccounting", "Hạch toán quỹ lương TK 334 & TK 338", "Đồng bộ bảng lương vào chi phí hoạt động trong kỳ")
                }
            },
            new()
            {
                CaseCode = "CASE-14",
                Pillar = "B2B, CSKH & Quản trị",
                Title = "Hạ tầng Edge, API Gateway quan sát đa dịch vụ, địa giới hành chính VN 2025 & Vĩ mô 10 năm",
                Trigger = "Giám sát sức khỏe toàn hệ sinh thái 35 ứng dụng, quy hoạch kho vùng & phân tích chu kỳ vĩ mô",
                Summary = "Định tuyến tập trung và kiểm soát lưu lượng qua MiniGate, xác thực token RS256 qua MiniSSO, chuẩn hóa dữ liệu địa giới hành chính VN 2025 & tuyến vận tải qua MiniGeo, theo dõi biến động vĩ mô 10 năm qua MacroFlowAtlas và điều phối trực tiếp tại PersonalOpsHub.",
                LegalAndTaxRule = "Nghị quyết sắp xếp đơn vị hành chính Việt Nam 2025 (Cập nhật địa danh giao nhận, hóa đơn điện tử); An toàn thông tin & chống tấn công SSRF/Rate-limit.",
                AccountingNote = "Dữ liệu tỷ giá CNY/USD/VND và tín hiệu vĩ mô từ MacroFlowAtlas làm đầu vào chuẩn hóa giá vốn nhập khẩu và kế hoạch dòng tiền 12 tháng.",
                RelatedPlaybookCodes = new() { "PB-GOV-12", "PB-CUSTOMS-03" },
                AppChain = new()
                {
                    Step(1, "minigate", "API Gateway & quan sát sức khỏe dịch vụ", "Giám sát độ trễ, trạng thái và bảo vệ Rate Limiting"),
                    Step(2, "minisso", "Phát hành JWT RS256 & JWKS liên thông", "Xác thực chéo an toàn giữa các ứng dụng trong hệ sinh thái"),
                    Step(3, "minigeo", "Chuẩn hóa địa giới hành chính VN 2025", "Cập nhật mã tỉnh/xã mới cho địa chỉ kho, hóa đơn và vận đơn"),
                    Step(4, "macroflowatlas", "Phân tích chu kỳ vĩ mô & tỷ giá 10 năm", "Đánh giá xu hướng tỷ giá CNY/VND và sức mua ngành hàng"),
                    Step(5, "personalopshub", "Tổng hợp tín hiệu về Sổ cái & Cầu nối", "Kích hoạt đồng bộ trực tiếp sang 8 ứng dụng đích")
                }
            }
        };

        return new EcosystemBlueprintResponse
        {
            TotalApps = AppCatalog.Length,
            TotalCases = cases.Count,
            Domains = domains,
            Apps = AppCatalog.ToList(),
            BusinessCases = cases
        };
    }
}
