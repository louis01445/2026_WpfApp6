using System.Text.Json;
using System.Text.Json.Serialization;

namespace _2026_WpfApp6
{
    /// <summary>
    /// 空氣品質資料模型（同時相容臺南市 aqx_p_149 與全台灣 aqx_p_432 / data.json 格式）
    /// </summary>
    public class AQIdata
    {
        public string siteid { get; set; } = string.Empty;
        public string sitename { get; set; } = string.Empty;

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? county { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? itemid { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? itemname { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? itemengname { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? itemunit { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? monitordate { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? concentration { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtraFields { get; set; }

        [JsonIgnore]
        public string ResolvedCounty
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(county))
                    return county.Trim().Replace("台", "臺");
                string site = (sitename ?? "").Trim().Replace("台", "臺");
                foreach (var (c, sites) in CountyStations)
                {
                    if (site.StartsWith(c[..2]) || sites.Any(s => site == s || site.StartsWith(s + "(") || site.StartsWith(s + "（")))
                        return c;
                }
                return string.Empty;
            }
        }

        private static readonly (string County, string[] Sites)[] CountyStations =
        {
            ("基隆市", new[] { "基隆" }),
            ("臺北市", new[] { "士林", "大同", "中山", "古亭", "松山", "陽明", "萬華" }),
            ("新北市", new[] { "三重", "土城", "永和", "汐止", "板橋", "林口", "淡水", "富貴角", "菜寮", "新店", "新莊", "樹林" }),
            ("桃園市", new[] { "大園", "中壢", "平鎮", "桃園", "龍潭", "觀音" }),
            ("新竹市", new[] { "新竹" }),
            ("新竹縣", new[] { "竹東", "湖口" }),
            ("苗栗縣", new[] { "三義", "苗栗", "頭份" }),
            ("臺中市", new[] { "大里", "西屯", "沙鹿", "忠明", "臺灣大道", "豐原" }),
            ("彰化縣", new[] { "二林", "大城", "員林", "彰化", "線西" }),
            ("南投縣", new[] { "竹山", "南投", "埔里", "鹿谷" }),
            ("雲林縣", new[] { "斗六", "崙背", "麥寮", "臺西" }),
            ("嘉義市", new[] { "嘉義" }),
            ("嘉義縣", new[] { "朴子", "新港" }),
            ("臺南市", new[] { "安南", "林森", "善化", "新營", "臺南", "麻豆", "學甲" }),
            ("高雄市", new[] { "大寮", "小港", "仁武", "左營", "林園", "前金", "前鎮", "美濃", "復興", "楠梓", "鳳山", "橋頭", "湖內" }),
            ("屏東縣", new[] { "屏東", "恆春", "潮州", "琉球", "枋山" }),
            ("宜蘭縣", new[] { "冬山", "宜蘭" }),
            ("花蓮縣", new[] { "花蓮" }),
            ("臺東縣", new[] { "臺東", "關山" }),
            ("澎湖縣", new[] { "馬公" }),
            ("金門縣", new[] { "金門" }),
            ("連江縣", new[] { "馬祖" })
        };

        [JsonIgnore]
        public string ItemKey =>
            !string.IsNullOrWhiteSpace(itemengname) ? itemengname.Trim() :
            !string.IsNullOrWhiteSpace(itemname) ? itemname.Trim() : (itemid ?? "").Trim();

        [JsonIgnore]
        public string DisplayName =>
            !string.IsNullOrWhiteSpace(sitename) ? sitename.Trim() :
            new[] { "stationname", "station", "name", "location", "area", "county", "city" }
                .Select(GetExtraString).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))
            ?? (!string.IsNullOrWhiteSpace(monitordate) ? monitordate.Trim() : siteid);

        [JsonIgnore]
        public string RecordTime =>
            !string.IsNullOrWhiteSpace(monitordate) ? monitordate :
            new[] { "publishtime", "datacreationdate", "date", "time", "importdate" }
                .Select(GetExtraString).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? string.Empty;

        [JsonIgnore]
        public double NumericConcentration =>
            double.TryParse(concentration, out double v) ? v : 0;

        public string GetExtraString(string key) =>
            ExtraFields != null && ExtraFields.TryGetValue(key, out var el) ? el.ToString() : string.Empty;

        public double GetExtraNumeric(string key) =>
            double.TryParse(GetExtraString(key), out double v) ? v : 0;
    }
}
