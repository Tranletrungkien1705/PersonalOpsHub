using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using PersonalOpsHub.Data;

namespace PersonalOpsHub.Services;

/// <summary>
/// Tạo, ký số XAdES-BES (XML-DSig RSA-SHA256) và kiểm định tuân thủ 12 điểm Hóa đơn điện tử
/// Thông tư 78/2021/TT-BTC (PBan 2.1.0) + phong bì REST JSON đẩy Cổng Hilo CQT.
/// </summary>
public sealed class Tt78HiloXmlService
{
    public const string HiloUatEndpoint = "https://uatapitctn.hilo.com.vn/api/einvoicesolution/send";
    private const string SellerName = "CÔNG TY TNHH VẬN HÀNH THƯƠNG MẠI PERSONALOPSHUB";
    private const string SellerTaxCode = "0109862026";
    private const string SellerAddress = "Số 28 Nguyễn Trãi, Phường Thượng Đình, Quận Thanh Xuân, Hà Nội";
    private const string SellerPhone = "0908668268";
    private const string SellerEmail = "ketoan@personalopshub.vn";
    private const string ProviderTaxCode = "0316998877";
    private const string InvoiceTemplateCode = "1";
    private const string InvoiceSeriesCode = "1C26TYY";
    private const string HiloSenderCode = "V0109862026";
    private const string HiloReceiverCode = "TCT";
    private const int HiloMessageType = 200;

    private static readonly Lazy<X509Certificate2> CachedSigningCert = new(CreateSelfSignedCertificate, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly IShipmentLedgerService _ledger;

    public Tt78HiloXmlService(IShipmentLedgerService ledger)
    {
        _ledger = ledger;
    }

    public async Task<Tt78HiloPreviewResponse?> BuildForBatchAsync(
        AppDbContext db,
        int batchId,
        CancellationToken ct = default)
    {
        var batch = await _ledger.GetBatchByIdAsync(db, batchId, ct);
        if (batch == null)
        {
            return null;
        }

        var vatRatePct = batch.ImportVatRatePct == 10m ? 10m : 8m;
        var quantity = batch.QuantitySold > 0
            ? batch.QuantitySold
            : Math.Max(1, batch.QuantityOrdered - batch.QuantityDamaged);
        var grossUnitPrice = batch.ExpectedUnitSalePriceVnd > 0m ? batch.ExpectedUnitSalePriceVnd : 100_000m;
        var preTaxUnitPrice = Math.Round(grossUnitPrice / (1m + vatRatePct / 100m), 0, MidpointRounding.AwayFromZero);

        // Chưa có số thật thì để 00000000, không mượn mã lô làm số hóa đơn.
        var hasRealNumber = !string.IsNullOrWhiteSpace(batch.InvoiceNumber) && !batch.InvoiceNumberIsTemporary;
        var invoiceNumber = FormatEightDigitInvoiceNo(hasRealNumber ? batch.InvoiceNumber : null, 0);
        var issueDate = DateOnly.FromDateTime(batch.UpdatedAtUtc == default ? DateTime.UtcNow : batch.UpdatedAtUtc);
        var isCorp = batch.TaxEntityType.Contains("CORP", StringComparison.OrdinalIgnoreCase);

        var docInput = new InvoiceBuildInput(
            DocumentCode: batch.BatchCode,
            InvoiceNumber: invoiceNumber,
            IssueDate: issueDate,
            PaymentMethod: "TM/CK",
            BuyerName: isCorp
                ? $"CÔNG TY TNHH PHÂN PHỐI KHO {(string.IsNullOrWhiteSpace(batch.DestinationWarehouse) ? "MIỀN NAM" : batch.DestinationWarehouse.ToUpperInvariant())}"
                : $"Hộ kinh doanh / Đối tác nhận lô {batch.BatchCode}",
            BuyerTaxCode: isCorp ? "0317558899" : "0108889999",
            BuyerContactName: "Nguyễn Minh Quân",
            BuyerAddress: string.IsNullOrWhiteSpace(batch.DestinationWarehouse)
                ? "Kho Thủ Đức, TP. Hồ Chí Minh"
                : batch.DestinationWarehouse,
            Lines: new[]
            {
                new InvoiceLineInput(
                    LineNo: 1,
                    SkuCode: batch.SkuCode,
                    ProductName: batch.ProductName,
                    Unit: "Chiếc",
                    Quantity: quantity,
                    UnitPricePreVat: preTaxUnitPrice,
                    VatRatePct: vatRatePct)
            });

        return GenerateSignAndValidate(docInput);
    }

    public static string NumberToVietnameseWords(long amount)
    {
        if (amount == 0)
        {
            return "Không đồng chẵn./.";
        }

        var prefix = amount < 0 ? "Âm " : string.Empty;
        var remaining = Math.Abs(amount);
        string[] scales = { "", " nghìn", " triệu", " tỷ", " nghìn tỷ", " triệu tỷ" };
        var groups = new List<int>();
        while (remaining > 0)
        {
            groups.Add((int)(remaining % 1000));
            remaining /= 1000;
        }

        var parts = new List<string>();
        for (var i = groups.Count - 1; i >= 0; i--)
        {
            var groupValue = groups[i];
            if (groupValue == 0)
            {
                continue;
            }

            var readZeroHundreds = i < groups.Count - 1;
            var groupText = ReadThreeDigits(groupValue, readZeroHundreds);
            parts.Add($"{groupText}{scales[i]}");
        }

        var combined = prefix + string.Join(" ", parts).Trim();
        var normalized = char.ToUpper(combined[0], CultureInfo.GetCultureInfo("vi-VN")) + combined[1..];
        return $"{normalized} đồng chẵn./.";
    }

    private static string ReadThreeDigits(int number, bool readZeroHundreds)
    {
        string[] digits = { "không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín" };
        var hundreds = number / 100;
        var tens = (number % 100) / 10;
        var ones = number % 10;
        var sb = new StringBuilder();

        if (hundreds > 0 || readZeroHundreds)
        {
            sb.Append(digits[hundreds]).Append(" trăm");
        }

        if (tens > 1)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(digits[tens]).Append(" mươi");
            if (ones == 1)
            {
                sb.Append(" mốt");
            }
            else if (ones == 4)
            {
                sb.Append(" tư");
            }
            else if (ones == 5)
            {
                sb.Append(" lăm");
            }
            else if (ones > 0)
            {
                sb.Append(' ').Append(digits[ones]);
            }
        }
        else if (tens == 1)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append("mười");
            if (ones == 5)
            {
                sb.Append(" lăm");
            }
            else if (ones > 0)
            {
                sb.Append(' ').Append(digits[ones]);
            }
        }
        else if (ones > 0)
        {
            if (sb.Length > 0)
            {
                sb.Append(" linh ");
            }
            sb.Append(digits[ones]);
        }

        return sb.ToString();
    }

    private Tt78HiloPreviewResponse GenerateSignAndValidate(InvoiceBuildInput input)
    {
        var computedLines = input.Lines.Select(line =>
        {
            var preTaxTotal = line.Quantity * line.UnitPricePreVat;
            var vatAmount = Math.Round(preTaxTotal * (line.VatRatePct / 100m), 0, MidpointRounding.AwayFromZero);
            return new ComputedLine(line, preTaxTotal, vatAmount);
        }).ToList();

        var totalPreTax = computedLines.Sum(l => l.PreTaxTotal);
        var vatGroups = computedLines
            .GroupBy(l => l.Line.VatRatePct)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var groupPreTax = g.Sum(x => x.PreTaxTotal);
                var groupVat = Math.Round(groupPreTax * (g.Key / 100m), 0, MidpointRounding.AwayFromZero);
                return new VatSummaryGroup($"{g.Key:0}%", groupPreTax, groupVat);
            })
            .ToList();

        var totalVat = vatGroups.Sum(g => g.VatAmount);
        var totalAmount = totalPreTax + totalVat;
        var amountWords = NumberToVietnameseWords((long)totalAmount);

        var unsignedXml = BuildUnsignedTt78Xml(input, computedLines, vatGroups, totalPreTax, totalVat, totalAmount, amountWords);
        var signedXml = SignXmlXadesBes(unsignedXml, out var certSubject);

        var messageId = $"{HiloSenderCode}{Guid.NewGuid():N}".ToUpperInvariant();
        if (messageId.Length > 46)
        {
            messageId = messageId[..46];
        }

        var envelope = new Tt78HiloEnvelopeDto
        {
            PBan = "2.1.0",
            MNGui = HiloSenderCode,
            MNNhan = HiloReceiverCode,
            MLTDiep = HiloMessageType,
            MTDiep = messageId,
            MST = SellerTaxCode,
            SLuong = 1,
            XmlData = new List<Tt78HiloEnvelopeItemDto>
            {
                new() { Xml = signedXml }
            }
        };

        var checks = ValidateTt78Compliance(signedXml, envelope, out var signatureVerified);
        var allPassed = checks.All(c => c.Passed);

        return new Tt78HiloPreviewResponse
        {
            Valid = allPassed,
            SignatureVerified = signatureVerified,
            HiloEndpoint = HiloUatEndpoint,
            DocumentCode = input.DocumentCode,
            InvoiceSerial = InvoiceSeriesCode,
            InvoiceNumber = input.InvoiceNumber,
            SellerTaxCode = SellerTaxCode,
            CertificateSubject = certSubject,
            TotalPreTaxVnd = totalPreTax,
            TotalVatVnd = totalVat,
            TotalAmountVnd = totalAmount,
            TotalAmountWords = amountWords,
            Checks = checks,
            Xml = signedXml,
            HiloEnvelope = envelope
        };
    }

    private static string BuildUnsignedTt78Xml(
        InvoiceBuildInput input,
        IReadOnlyList<ComputedLine> lines,
        IReadOnlyList<VatSummaryGroup> vatGroups,
        decimal totalPreTax,
        decimal totalVat,
        decimal totalAmount,
        string amountWords)
    {
        var doc = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement("HDon",
                new XElement("DLHDon",
                    new XAttribute("Id", "InvoiceData"),
                    new XElement("TTChung",
                        new XElement("PBan", "2.1.0"),
                        new XElement("THDon", "Hóa đơn giá trị gia tăng"),
                        new XElement("KHMSHDon", InvoiceTemplateCode),
                        new XElement("KHHDon", InvoiceSeriesCode),
                        new XElement("SHDon", input.InvoiceNumber),
                        new XElement("NLap", input.IssueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                        new XElement("DVTTe", "VND"),
                        new XElement("TGia", "1"),
                        new XElement("HTTToan", input.PaymentMethod),
                        new XElement("MSTTCGP", ProviderTaxCode)
                    ),
                    new XElement("NDHDon",
                        new XElement("NBan",
                            new XElement("Ten", SellerName),
                            new XElement("MST", SellerTaxCode),
                            new XElement("DChi", SellerAddress),
                            new XElement("SDThoai", SellerPhone),
                            new XElement("DCTDTu", SellerEmail)
                        ),
                        new XElement("NMua",
                            new XElement("Ten", input.BuyerName),
                            new XElement("MST", input.BuyerTaxCode),
                            new XElement("HVTNMHang", input.BuyerContactName),
                            new XElement("DChi", input.BuyerAddress)
                        ),
                        new XElement("DSHHDVu",
                            lines.Select(item => new XElement("HHDVu",
                                new XElement("TChat", "1"),
                                new XElement("STT", item.Line.LineNo.ToString(CultureInfo.InvariantCulture)),
                                new XElement("MHHDVu", item.Line.SkuCode),
                                new XElement("THHDVu", item.Line.ProductName),
                                new XElement("DVTinh", item.Line.Unit),
                                new XElement("SLuong", item.Line.Quantity.ToString(CultureInfo.InvariantCulture)),
                                new XElement("DGia", item.Line.UnitPricePreVat.ToString("0", CultureInfo.InvariantCulture)),
                                new XElement("TLCKhau", "0"),
                                new XElement("STCKhau", "0"),
                                new XElement("ThTien", item.PreTaxTotal.ToString("0", CultureInfo.InvariantCulture)),
                                new XElement("TSuat", $"{item.Line.VatRatePct:0}%")
                            ))
                        ),
                        new XElement("TToan",
                            new XElement("THTTLTSuat",
                                vatGroups.Select(g => new XElement("LTSuat",
                                    new XElement("TSuat", g.VatLabel),
                                    new XElement("ThTien", g.PreTaxTotal.ToString("0", CultureInfo.InvariantCulture)),
                                    new XElement("TThue", g.VatAmount.ToString("0", CultureInfo.InvariantCulture))
                                ))
                            ),
                            new XElement("TgTCThue", totalPreTax.ToString("0", CultureInfo.InvariantCulture)),
                            new XElement("TgTThue", totalVat.ToString("0", CultureInfo.InvariantCulture)),
                            new XElement("TgTTTBSo", totalAmount.ToString("0", CultureInfo.InvariantCulture)),
                            new XElement("TgTTTBChu", amountWords)
                        )
                    )
                ),
                new XElement("DSCKS",
                    new XElement("NBan")
                )
            )
        );

        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = true,
            IndentChars = "  ",
            NewLineChars = "\n"
        }))
        {
            doc.Save(writer);
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static string SignXmlXadesBes(string unsignedXml, out string certSubject)
    {
        var xmlDoc = new XmlDocument { PreserveWhitespace = true };
        xmlDoc.LoadXml(unsignedXml);

        var cert = CachedSigningCert.Value;
        certSubject = cert.Subject;
        var rsaKey = cert.GetRSAPrivateKey()
            ?? throw new InvalidOperationException("Không thể truy xuất khóa riêng RSA để ký XAdES-BES.");

        var sigId = "sig-" + Guid.NewGuid().ToString("N")[..8];
        var signedXml = new XadesSignedXml(xmlDoc)
        {
            SigningKey = rsaKey
        };
        signedXml.Signature.Id = sigId;
        signedXml.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
        signedXml.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;

        var invoiceRef = new Reference("#InvoiceData")
        {
            DigestMethod = SignedXml.XmlDsigSHA256Url
        };
        invoiceRef.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        invoiceRef.AddTransform(new XmlDsigC14NTransform());
        signedXml.AddReference(invoiceRef);

        const string xadesNs = "http://uri.etsi.org/01903/v1.3.2#";
        var qualifyingProps = xmlDoc.CreateElement("xades", "QualifyingProperties", xadesNs);
        qualifyingProps.SetAttribute("Target", $"#{sigId}");

        var signedProps = xmlDoc.CreateElement("xades", "SignedProperties", xadesNs);
        signedProps.SetAttribute("Id", "sigprops");

        var signedSigProps = xmlDoc.CreateElement("xades", "SignedSignatureProperties", xadesNs);
        var signingTime = xmlDoc.CreateElement("xades", "SigningTime", xadesNs);
        signingTime.InnerText = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7))
            .ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        signedSigProps.AppendChild(signingTime);
        signedProps.AppendChild(signedSigProps);
        qualifyingProps.AppendChild(signedProps);

        var holder = xmlDoc.CreateElement("holder");
        holder.AppendChild(qualifyingProps);
        var dataObject = new DataObject
        {
            Data = holder.ChildNodes
        };
        signedXml.AddObject(dataObject);

        var propsRef = new Reference("#sigprops")
        {
            Type = "http://uri.etsi.org/01903#SignedProperties",
            DigestMethod = SignedXml.XmlDsigSHA256Url
        };
        propsRef.AddTransform(new XmlDsigExcC14NTransform());
        signedXml.AddReference(propsRef);

        var keyInfo = new KeyInfo();
        var x509Data = new KeyInfoX509Data(cert);
        x509Data.AddSubjectName(cert.Subject);
        keyInfo.AddClause(x509Data);
        signedXml.KeyInfo = keyInfo;

        signedXml.ComputeSignature();

        var signatureElement = signedXml.GetXml();
        var nBanSignatureNode = xmlDoc.SelectSingleNode("/HDon/DSCKS/NBan")
            ?? throw new InvalidOperationException("Thiếu nút <DSCKS><NBan> trong XML hóa đơn.");
        nBanSignatureNode.AppendChild(xmlDoc.ImportNode(signatureElement, true));

        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = false
        }))
        {
            xmlDoc.Save(writer);
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static List<Tt78CheckItemDto> ValidateTt78Compliance(
        string signedXml,
        Tt78HiloEnvelopeDto envelope,
        out bool signatureVerified)
    {
        var checks = new List<Tt78CheckItemDto>(12);
        signatureVerified = false;

        var xmlDoc = new XmlDocument { PreserveWhitespace = true };
        var xmlParsed = false;
        try
        {
            xmlDoc.LoadXml(signedXml);
            xmlParsed = xmlDoc.DocumentElement?.Name == "HDon"
                && xmlDoc.SelectSingleNode("/HDon/DLHDon[@Id='InvoiceData']") != null;
        }
        catch
        {
            xmlParsed = false;
        }

        checks.Add(new Tt78CheckItemDto(
            "XML_PARSE",
            "1. Cấu trúc gốc <HDon>/<DLHDon Id=\"InvoiceData\">",
            xmlParsed,
            xmlParsed ? "XmlDocument.LoadXml thành công, đúng nút gốc TT78." : "Không thể phân tích XML hoặc thiếu DLHDon."));

        var pBan = NodeText(xmlDoc, "/HDon/DLHDon/TTChung/PBan");
        checks.Add(new Tt78CheckItemDto(
            "PBAN_210",
            "2. Phiên bản chuẩn dữ liệu PBan = 2.1.0",
            pBan == "2.1.0",
            $"PBan=\"{pBan}\" theo Thông tư 78/2021/TT-BTC."));

        var khms = NodeText(xmlDoc, "/HDon/DLHDon/TTChung/KHMSHDon");
        var khhd = NodeText(xmlDoc, "/HDon/DLHDon/TTChung/KHHDon");
        var shdon = NodeText(xmlDoc, "/HDon/DLHDon/TTChung/SHDon");
        var nlap = NodeText(xmlDoc, "/HDon/DLHDon/TTChung/NLap");
        var dvtte = NodeText(xmlDoc, "/HDon/DLHDon/TTChung/DVTTe");
        var tgia = NodeText(xmlDoc, "/HDon/DLHDon/TTChung/TGia");
        var httt = NodeText(xmlDoc, "/HDon/DLHDon/TTChung/HTTToan");
        var msttCgp = NodeText(xmlDoc, "/HDon/DLHDon/TTChung/MSTTCGP");
        var ttChungOk = khms == "1"
            && !string.IsNullOrWhiteSpace(khhd)
            && shdon.Length == 8 && shdon.All(char.IsDigit)
            && DateOnly.TryParseExact(nlap, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            && dvtte == "VND"
            && tgia == "1"
            && !string.IsNullOrWhiteSpace(httt)
            && !string.IsNullOrWhiteSpace(msttCgp);
        checks.Add(new Tt78CheckItemDto(
            "MAU_KYHIEU_SO",
            "3. Thông tin chung hóa đơn (KHMSHDon, KHHDon, SHDon 8 số, NLap)",
            ttChungOk,
            $"Mẫu {khms}, Ký hiệu {khhd}, Số {shdon}, Ngày {nlap}, {dvtte}/{httt}."));

        var nBanTen = NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/NBan/Ten");
        var nBanMst = NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/NBan/MST");
        var nBanDChi = NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/NBan/DChi");
        var nBanSdt = NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/NBan/SDThoai");
        var nBanEmail = NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/NBan/DCTDTu");
        var nBanOk = !string.IsNullOrWhiteSpace(nBanTen)
            && nBanMst.Length is 10 or 14
            && !string.IsNullOrWhiteSpace(nBanDChi)
            && !string.IsNullOrWhiteSpace(nBanSdt)
            && !string.IsNullOrWhiteSpace(nBanEmail);
        checks.Add(new Tt78CheckItemDto(
            "NBAN_INFO",
            "4. Thông tin Người bán <NBan> (Ten, MST, DChi, SDThoai, DCTDTu)",
            nBanOk,
            $"MST {nBanMst} · {nBanTen}."));

        var nMuaTen = NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/NMua/Ten");
        var nMuaMst = NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/NMua/MST");
        var nMuaHvt = NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/NMua/HVTNMHang");
        var nMuaDChi = NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/NMua/DChi");
        var nMuaOk = !string.IsNullOrWhiteSpace(nMuaTen)
            && !string.IsNullOrWhiteSpace(nMuaMst)
            && !string.IsNullOrWhiteSpace(nMuaHvt)
            && !string.IsNullOrWhiteSpace(nMuaDChi);
        checks.Add(new Tt78CheckItemDto(
            "NMUA_INFO",
            "5. Thông tin Người mua <NMua> (Ten, MST, HVTNMHang, DChi)",
            nMuaOk,
            $"{nMuaTen} · MST {nMuaMst}."));

        var lineNodes = xmlDoc.SelectNodes("/HDon/DLHDon/NDHDon/DSHHDVu/HHDVu");
        var linesSum = 0m;
        var linesOk = lineNodes != null && lineNodes.Count > 0;
        if (lineNodes != null)
        {
            foreach (XmlNode ln in lineNodes)
            {
                var qtyOk = decimal.TryParse(ln.SelectSingleNode("SLuong")?.InnerText, NumberStyles.Any, CultureInfo.InvariantCulture, out var qty) && qty > 0m;
                var priceOk = decimal.TryParse(ln.SelectSingleNode("DGia")?.InnerText, NumberStyles.Any, CultureInfo.InvariantCulture, out var price) && price >= 0m;
                var totalOk = decimal.TryParse(ln.SelectSingleNode("ThTien")?.InnerText, NumberStyles.Any, CultureInfo.InvariantCulture, out var thTien) && thTien == qty * price;
                var tSuat = ln.SelectSingleNode("TSuat")?.InnerText?.Trim() ?? string.Empty;
                var tChat = ln.SelectSingleNode("TChat")?.InnerText?.Trim() ?? string.Empty;
                if (!qtyOk || !priceOk || !totalOk || (tSuat != "8%" && tSuat != "10%") || tChat != "1")
                {
                    linesOk = false;
                }
                linesSum += thTien;
            }
        }

        checks.Add(new Tt78CheckItemDto(
            "DSHHDVU_LINES",
            "6. Danh sách hàng hóa dịch vụ <DSHHDVu>/<HHDVu>",
            linesOk,
            $"{lineNodes?.Count ?? 0} dòng hàng hợp lệ, tổng tiền trước thuế {linesSum:N0}đ."));

        var ltSuatNodes = xmlDoc.SelectNodes("/HDon/DLHDon/NDHDon/TToan/THTTLTSuat/LTSuat");
        var ltSumPreTax = 0m;
        var ltSumVat = 0m;
        var ltSuatOk = ltSuatNodes != null && ltSuatNodes.Count > 0;
        if (ltSuatNodes != null)
        {
            foreach (XmlNode lt in ltSuatNodes)
            {
                var preOk = decimal.TryParse(lt.SelectSingleNode("ThTien")?.InnerText, NumberStyles.Any, CultureInfo.InvariantCulture, out var pre);
                var vatOk = decimal.TryParse(lt.SelectSingleNode("TThue")?.InnerText, NumberStyles.Any, CultureInfo.InvariantCulture, out var vat);
                if (!preOk || !vatOk) ltSuatOk = false;
                ltSumPreTax += pre;
                ltSumVat += vat;
            }
        }

        checks.Add(new Tt78CheckItemDto(
            "TTOAN_THUETONG",
            "7. Bảng tổng hợp thuế suất <THTTLTSuat>/<LTSuat>",
            ltSuatOk && ltSumPreTax == linesSum,
            $"Tổng hợp thuế suất: Chịu thuế {ltSumPreTax:N0}đ, Tiền thuế {ltSumVat:N0}đ."));

        var tgTCThueOk = decimal.TryParse(NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/TToan/TgTCThue"), NumberStyles.Any, CultureInfo.InvariantCulture, out var tgTCThue);
        var tgTThueOk = decimal.TryParse(NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/TToan/TgTThue"), NumberStyles.Any, CultureInfo.InvariantCulture, out var tgTThue);
        var tgTTTBSoOk = decimal.TryParse(NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/TToan/TgTTTBSo"), NumberStyles.Any, CultureInfo.InvariantCulture, out var tgTTTBSo);
        var arithmeticOk = tgTCThueOk && tgTThueOk && tgTTTBSoOk
            && tgTCThue == linesSum
            && tgTThue == ltSumVat
            && tgTCThue + tgTThue == tgTTTBSo;
        checks.Add(new Tt78CheckItemDto(
            "TTOAN_ARITHMETIC",
            "8. Đối soát số học TgTCThue + TgTThue == TgTTTBSo",
            arithmeticOk,
            $"{tgTCThue:N0} + {tgTThue:N0} = {tgTTTBSo:N0}đ."));

        var tgTTTBChu = NodeText(xmlDoc, "/HDon/DLHDon/NDHDon/TToan/TgTTTBChu");
        var expectedWords = NumberToVietnameseWords((long)tgTTTBSo);
        var wordsOk = !string.IsNullOrWhiteSpace(tgTTTBChu)
            && string.Equals(tgTTTBChu, expectedWords, StringComparison.Ordinal)
            && tgTTTBChu.Contains("đồng", StringComparison.OrdinalIgnoreCase);
        checks.Add(new Tt78CheckItemDto(
            "TGTTTBCHU_VIETNAMESE",
            "9. Tổng tiền thanh toán bằng chữ tiếng Việt <TgTTTBChu>",
            wordsOk,
            tgTTTBChu));

        var sigNode = xmlDoc.SelectSingleNode("/HDon/DSCKS/NBan/*[local-name()='Signature']") as XmlElement;
        var nsMgr = new XmlNamespaceManager(xmlDoc.NameTable);
        nsMgr.AddNamespace("ds", SignedXml.XmlDsigNamespaceUrl);
        nsMgr.AddNamespace("xades", "http://uri.etsi.org/01903/v1.3.2#");
        var hasInvoiceRef = sigNode?.SelectSingleNode(".//ds:Reference[@URI='#InvoiceData']", nsMgr) != null;
        var hasSigPropsRef = sigNode?.SelectSingleNode(".//ds:Reference[@URI='#sigprops']", nsMgr) != null;
        var hasSigningTime = !string.IsNullOrWhiteSpace(sigNode?.SelectSingleNode(".//xades:SigningTime", nsMgr)?.InnerText);
        var hasSubjectName = !string.IsNullOrWhiteSpace(sigNode?.SelectSingleNode(".//ds:X509SubjectName", nsMgr)?.InnerText);
        var xadesStructOk = sigNode != null && hasInvoiceRef && hasSigPropsRef && hasSigningTime && hasSubjectName;
        checks.Add(new Tt78CheckItemDto(
            "XADES_STRUCTURE",
            "10. Cấu trúc chữ ký số XAdES-BES (#InvoiceData + #sigprops + X509SubjectName)",
            xadesStructOk,
            xadesStructOk ? "Đầy đủ thẻ <Signature> trong <DSCKS><NBan>, SigningTime và X509SubjectName." : "Thiếu thành phần XAdES-BES."));

        if (sigNode != null)
        {
            try
            {
                var verifier = new XadesSignedXml(xmlDoc);
                verifier.LoadXml(sigNode);
                signatureVerified = verifier.CheckSignature();
            }
            catch
            {
                signatureVerified = false;
            }
        }

        checks.Add(new Tt78CheckItemDto(
            "CRYPTO_VERIFY",
            "11. Xác thực mật mã RSA-SHA256 SignedXml.CheckSignature()",
            signatureVerified,
            signatureVerified ? "CheckSignature() == true · Toàn vẹn dữ liệu #InvoiceData & #sigprops." : "Xác thực chữ ký số thất bại."));

        var envelopeOk = envelope.PBan == "2.1.0"
            && !string.IsNullOrWhiteSpace(envelope.MNGui)
            && !string.IsNullOrWhiteSpace(envelope.MNNhan)
            && envelope.MLTDiep == 200
            && !string.IsNullOrWhiteSpace(envelope.MTDiep)
            && !string.IsNullOrWhiteSpace(envelope.MST)
            && envelope.SLuong == 1
            && envelope.XmlData.Count == 1
            && !string.IsNullOrWhiteSpace(envelope.XmlData[0].Xml);
        checks.Add(new Tt78CheckItemDto(
            "HILO_ENVELOPE",
            "12. Phong bì REST JSON Cổng Hilo CQT (POST /api/einvoicesolution/send)",
            envelopeOk,
            $"PBan={envelope.PBan}, MLTDiep={envelope.MLTDiep}, MNGui={envelope.MNGui}, MNNhan={envelope.MNNhan}, SLuong={envelope.SLuong}."));

        return checks;
    }

    private static string NodeText(XmlDocument doc, string xpath)
        => doc.SelectSingleNode(xpath)?.InnerText?.Trim() ?? string.Empty;

    private static string FormatEightDigitInvoiceNo(string? raw, int fallbackSeed)
    {
        var digits = new string((raw ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length >= 8)
        {
            return digits[^8..];
        }

        if (digits.Length > 0 && long.TryParse(digits, out var parsed) && parsed > 0)
        {
            return (parsed % 100_000_000L).ToString("00000000", CultureInfo.InvariantCulture);
        }

        return Math.Abs(fallbackSeed % 100_000_000).ToString("00000000", CultureInfo.InvariantCulture);
    }

    private static X509Certificate2 CreateSelfSignedCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            $"CN={SellerName}, O=PersonalOpsHub, L=Ha Noi, C=VN",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));

        var cert = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(3));

        return new X509Certificate2(cert.Export(X509ContentType.Pfx));
    }

    private sealed class XadesSignedXml : SignedXml
    {
        public XadesSignedXml(XmlDocument doc) : base(doc)
        {
        }

        public override XmlElement? GetIdElement(XmlDocument? document, string idValue)
        {
            var found = base.GetIdElement(document, idValue);
            if (found != null)
            {
                return found;
            }

            if (Signature?.ObjectList != null)
            {
                foreach (DataObject dataObject in Signature.ObjectList)
                {
                    if (dataObject.Data == null) continue;
                    foreach (XmlNode node in dataObject.Data)
                    {
                        var match = FindByIdRecursive(node, idValue);
                        if (match != null)
                        {
                            return match;
                        }
                    }
                }
            }

            return null;
        }

        private static XmlElement? FindByIdRecursive(XmlNode node, string idValue)
        {
            if (node is XmlElement el &&
                (string.Equals(el.GetAttribute("Id"), idValue, StringComparison.Ordinal) ||
                 string.Equals(el.GetAttribute("id"), idValue, StringComparison.Ordinal) ||
                 string.Equals(el.GetAttribute("ID"), idValue, StringComparison.Ordinal)))
            {
                return el;
            }

            foreach (XmlNode child in node.ChildNodes)
            {
                var found = FindByIdRecursive(child, idValue);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }

    private sealed record InvoiceLineInput(
        int LineNo,
        string SkuCode,
        string ProductName,
        string Unit,
        int Quantity,
        decimal UnitPricePreVat,
        decimal VatRatePct);

    private sealed record InvoiceBuildInput(
        string DocumentCode,
        string InvoiceNumber,
        DateOnly IssueDate,
        string PaymentMethod,
        string BuyerName,
        string BuyerTaxCode,
        string BuyerContactName,
        string BuyerAddress,
        IReadOnlyList<InvoiceLineInput> Lines);

    private sealed record ComputedLine(InvoiceLineInput Line, decimal PreTaxTotal, decimal VatAmount);

    private sealed record VatSummaryGroup(string VatLabel, decimal PreTaxTotal, decimal VatAmount);
}

public sealed record Tt78CheckItemDto(
    string Code,
    string Title,
    bool Passed,
    string Detail);

public sealed class Tt78HiloEnvelopeItemDto
{
    [JsonPropertyName("Xml")]
    public string Xml { get; set; } = string.Empty;
}

public sealed class Tt78HiloEnvelopeDto
{
    [JsonPropertyName("PBan")]
    public string PBan { get; set; } = "2.1.0";

    [JsonPropertyName("MNGui")]
    public string MNGui { get; set; } = string.Empty;

    [JsonPropertyName("MNNhan")]
    public string MNNhan { get; set; } = string.Empty;

    [JsonPropertyName("MLTDiep")]
    public int MLTDiep { get; set; } = 200;

    [JsonPropertyName("MTDiep")]
    public string MTDiep { get; set; } = string.Empty;

    [JsonPropertyName("MST")]
    public string MST { get; set; } = string.Empty;

    [JsonPropertyName("SLuong")]
    public int SLuong { get; set; } = 1;

    [JsonPropertyName("XmlData")]
    public List<Tt78HiloEnvelopeItemDto> XmlData { get; set; } = new();
}

public sealed class Tt78HiloPreviewResponse
{
    public bool Valid { get; set; }
    public bool SignatureVerified { get; set; }
    public string HiloEndpoint { get; set; } = Tt78HiloXmlService.HiloUatEndpoint;
    public string DocumentCode { get; set; } = string.Empty;
    public string InvoiceSerial { get; set; } = string.Empty;
    public string InvoiceNumber { get; set; } = string.Empty;
    public string SellerTaxCode { get; set; } = string.Empty;
    public string CertificateSubject { get; set; } = string.Empty;
    public decimal TotalPreTaxVnd { get; set; }
    public decimal TotalVatVnd { get; set; }
    public decimal TotalAmountVnd { get; set; }
    public string TotalAmountWords { get; set; } = string.Empty;
    public List<Tt78CheckItemDto> Checks { get; set; } = new();
    public string Xml { get; set; } = string.Empty;
    public Tt78HiloEnvelopeDto HiloEnvelope { get; set; } = new();
}
