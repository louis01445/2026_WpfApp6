using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.Win32;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace _2026_WpfApp6
{
    public partial class MainWindow : Window
    {
        private const string DefaultAqiUrl ="https://data.moenv.gov.tw/api/v2/aqx_p_434?api_key=e75b1660-e564-4107-aad5-a8be1f905dd9&limit=1000&sort=monitordate desc&format=";

        private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(10) };
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private static readonly string[] TaiwanCounties =
        {
            "基隆市", "臺北市", "新北市", "桃園市", "新竹市", "新竹縣", "苗栗縣",
            "臺中市", "彰化縣", "南投縣", "雲林縣", "嘉義市", "嘉義縣", "臺南市",
            "高雄市", "屏東縣", "宜蘭縣", "花蓮縣", "臺東縣", "澎湖縣", "金門縣", "連江縣"
        };

        private List<AQIdata> aqiDataList = new();
        private string currentApiUrl = DefaultAqiUrl;
        private string currentFormat = string.Empty;
        private string selectedChartType = "Column";
        private string selectedChartTypeName = "直條圖 (Column)";
        private string selectedCounty = "全部地區";
        private string selectedStation = "全部測站";
        private bool isUpdatingTimeFilters;
        private bool isDarkMode;

        public MainWindow()
        {
            InitializeComponent();
            InitializeTimeFilters();
        }

        // 切換亮色／暗色模式
        private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
        {
            isDarkMode = !isDarkMode;
            ThemeToggleButton.Content = isDarkMode ? "☀ 亮色模式" : "🌙 暗色模式";

            Resources["PageBgBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isDarkMode ? "#0B1120" : "#F1F5F9"));
            Resources["CardBgBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isDarkMode ? "#1E293B" : "#FFFFFF"));
            Resources["CardBorderBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isDarkMode ? "#334155" : "#CBD5E1"));
            Resources["TextPrimaryBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isDarkMode ? "#F1F5F9" : "#0F172A"));
            Resources["TextAccentBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isDarkMode ? "#38BDF8" : "#0077B6"));
            Resources["InputBgBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isDarkMode ? "#0F172A" : "#F8FAFC"));
        }

        // 點擊「輸入 / 修改 API 網址」按鈕：彈出視窗讓使用者填入 API 網址
        private void SetApiUrlButton_Click(object sender, RoutedEventArgs e)
        {
            Window dlg = new()
            {
                Title = "設定 API 網址",
                Width = 620,
                Height = 185,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                Owner = this,
                FontFamily = FontFamily
            };

            TextBox input = new() { Text = currentApiUrl, Height = 34, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0), FontSize = 13 };
            Button okBtn = new() { Content = "確定", Width = 90, Height = 32, IsDefault = true, Margin = new Thickness(0, 0, 10, 0) };
            Button cancelBtn = new() { Content = "取消", Width = 90, Height = 32, IsCancel = true };
            okBtn.Click += (_, _) => { dlg.DialogResult = true; };

            StackPanel btnRow = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            btnRow.Children.Add(okBtn);
            btnRow.Children.Add(cancelBtn);

            StackPanel root = new() { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = "請輸入 OpenData API 網址：", FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
            root.Children.Add(input);
            root.Children.Add(btnRow);
            dlg.Content = root;

            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(input.Text))
            {
                currentApiUrl = input.Text.Trim();
                GetAqiButton_Json.IsEnabled = true;
                GetAqiButton_CSV.IsEnabled = true;
                StatusTextBlock.Text = $"已更新 API 網址：{currentApiUrl}";
            }
        }

        // 切換按鈕互斥狀態（未載入資料時兩顆皆可點）
        private void UpdateFormatButtonsState()
        {
            bool hasData = aqiDataList.Count > 0;
            GetAqiButton_Json.IsEnabled = !hasData || currentFormat != "JSON";
            GetAqiButton_CSV.IsEnabled = !hasData || currentFormat != "CSV";
        }

        // 替換或補上網址中的 format 參數
        private static string BuildFormatUrl(string url, string format)
        {
            if (string.IsNullOrWhiteSpace(url)) return url;
            if (Regex.IsMatch(url, @"format=[^&]*", RegexOptions.IgnoreCase))
                return Regex.Replace(url, @"format=[^&]*", $"format={format}", RegexOptions.IgnoreCase);
            return $"{url}{(url.Contains('?') ? "&" : "?")}format={format}";
        }

        // 點擊「取得AQI-JSON」：向 API 讀取 JSON 並更新畫面與圖表
        private async void GetAqiButton_JSON_Click(object sender, RoutedEventArgs e)
        {
            string url = BuildFormatUrl(currentApiUrl, "JSON");
            currentApiUrl = url;
            SetLoading(true, "正在讀取 JSON 資料...");

            try
            {
                var (data, rawJson, source) = await FetchAqiJsonAsync(url);
                aqiDataList = data;
                currentFormat = "JSON";
                ContentTextBox.Text = rawJson;

                InitializeCountyFilters();
                InitializeStationFilters();
                InitializeFieldCheckBoxes();
                InitializeTimeFilters();
                UpdateContentText();
                SetLeftPanelsVisible(true);
                UpdateChart();
                UpdateStatus($"[{source}] 成功讀取 {aqiDataList.Count} 筆（JSON）");
            }
            catch (Exception ex)
            {
                ContentTextBox.Text = $"讀取發生錯誤：\n{ex.Message}";
                StatusTextBlock.Text = $"讀取失敗：{ex.Message}";
            }
            finally
            {
                SetLoading(false);
            }
        }

        // 點擊「取得AQI-CSV」：將已載入的 JSON 轉成 CSV（若尚未載入則先抓 JSON 再轉換）
        private async void GetAqiButton_CSV_Click(object sender, RoutedEventArgs e)
        {
            string url = BuildFormatUrl(currentApiUrl, "CSV");
            currentApiUrl = url;
            SetLoading(true, "正在轉換 CSV 資料...");

            try
            {
                string source = "JSON 轉 CSV";
                if (aqiDataList.Count == 0)
                {
                    var fetched = await FetchAqiJsonAsync(BuildFormatUrl(url, "JSON"));
                    aqiDataList = fetched.Data;
                    source = $"{fetched.Source} (轉 CSV)";
                    InitializeCountyFilters();
                    InitializeStationFilters();
                    InitializeFieldCheckBoxes();
                    InitializeTimeFilters();
                }

                currentFormat = "CSV";
                UpdateContentText();
                SetLeftPanelsVisible(true);
                UpdateChart();
                UpdateStatus($"[{source}] 共 {GetFilteredData().Count} 筆（CSV）");
            }
            catch (Exception ex)
            {
                ContentTextBox.Text = $"讀取發生錯誤：\n{ex.Message}";
                StatusTextBlock.Text = $"讀取失敗：{ex.Message}";
            }
            finally
            {
                SetLoading(false);
            }
        }

        // 從任意 OpenData JSON（陣列或含 records/data 的物件）解析為 List<AQIdata>
        private static List<AQIdata>? ParseAnyJsonArray(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
                return JsonSerializer.Deserialize<List<AQIdata>>(root.GetRawText(), _jsonOptions);

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (string key in new[] { "records", "data", "items", "result" })
                {
                    if (root.TryGetProperty(key, out var prop))
                    {
                        if (prop.ValueKind == JsonValueKind.Array)
                            return JsonSerializer.Deserialize<List<AQIdata>>(prop.GetRawText(), _jsonOptions);
                        if (prop.ValueKind == JsonValueKind.Object && prop.TryGetProperty("records", out var inner) && inner.ValueKind == JsonValueKind.Array)
                            return JsonSerializer.Deserialize<List<AQIdata>>(inner.GetRawText(), _jsonOptions);
                    }
                }
                foreach (var prop in root.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.Array)
                        return JsonSerializer.Deserialize<List<AQIdata>>(prop.Value.GetRawText(), _jsonOptions);
                }
            }
            return null;
        }

        // 優先從 API 讀取 JSON；失敗時改讀本機 data.json 或讓使用者手動選檔
        private async Task<(List<AQIdata> Data, string RawJson, string Source)> FetchAqiJsonAsync(string url)
        {
            if (!string.IsNullOrWhiteSpace(url))
            {
                try
                {
                    byte[] bytes = await _httpClient.GetByteArrayAsync(url);
                    string resp = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
                    var list = ParseAnyJsonArray(resp);
                    if (list is { Count: > 0 })
                        return (list, JsonSerializer.Serialize(list, _jsonOptions), "即時 API");
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
                {
                    StatusTextBlock.Text = $"API 串接失敗 ({ex.Message})，嘗試讀取本機檔案...";
                }
            }

            if (File.Exists("data.json"))
            {
                string json = await File.ReadAllTextAsync("data.json");
                var list = JsonSerializer.Deserialize<List<AQIdata>>(json, _jsonOptions) ?? new();
                return (list, json, "本機 data.json");
            }

            LoadingOverlay.Visibility = Visibility.Collapsed;
            if (MessageBox.Show("API 無法連線且找不到 data.json，是否手動選取檔案？", "找不到預設檔案",
                MessageBoxButton.OKCancel, MessageBoxImage.Information) == MessageBoxResult.OK)
            {
                OpenFileDialog dlg = new() { Title = "請選擇 data.json", Filter = "JSON 檔案 (*.json)|*.json|所有檔案 (*.*)|*.*" };
                if (dlg.ShowDialog() == true)
                {
                    string json = await File.ReadAllTextAsync(dlg.FileName);
                    var list = JsonSerializer.Deserialize<List<AQIdata>>(json, _jsonOptions) ?? new();
                    return (list, json, $"手動選取 ({Path.GetFileName(dlg.FileName)})");
                }
            }

            throw new FileNotFoundException("已取消選取本機 data.json 檔案。");
        }

        // 存檔按鈕：依目前格式儲存 JSON 或 CSV（CSV 使用 UTF-8 BOM 防 Excel 亂碼）
        private async void SaveDataButton_Click(object sender, RoutedEventArgs e)
        {
            if (aqiDataList.Count == 0 || string.IsNullOrWhiteSpace(ContentTextBox.Text))
            {
                MessageBox.Show("目前沒有可儲存的資料，請先讀取 AQI 資料。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            bool isCsv = currentFormat == "CSV";
            SaveFileDialog dlg = new()
            {
                Title = $"儲存 AQI {currentFormat} 資料",
                Filter = isCsv ? "CSV 檔案 (*.csv)|*.csv|所有檔案 (*.*)|*.*" : "JSON 檔案 (*.json)|*.json|所有檔案 (*.*)|*.*",
                DefaultExt = isCsv ? ".csv" : ".json",
                FileName = $"AQI_data_{DateTime.Now:yyyyMMdd_HHmm}.{(isCsv ? "csv" : "json")}"
            };

            if (dlg.ShowDialog() == true)
            {
                await File.WriteAllTextAsync(dlg.FileName, ContentTextBox.Text, new UTF8Encoding(isCsv));
                StatusTextBlock.Text = $"已儲存 {currentFormat} 檔案：{dlg.FileName}";
            }
        }

        // 取消顯示：清空文字區、隱藏圖表、清空選項、滑入收合左側面板並恢復按鈕
        private void Canceldisplaybutton_Click(object sender, RoutedEventArgs e)
        {
            ContentTextBox.Clear();
            ContentFormatHeader.Text = "資料原始內容";
            aqiDataList.Clear();
            currentFormat = string.Empty;

            InitializeCountyFilters();
            InitializeStationFilters();
            InitializeFieldCheckBoxes();
            InitializeTimeFilters();
            SetLeftPanelsVisible(false);
            UpdateChart();
            UpdateFormatButtonsState();
            StatusTextBlock.Text = "已取消顯示並清除圖表，請點擊「取得AQI-JSON」或「取得AQI-CSV」重新讀取資料。";
        }

        // 左側「測站地區＋資料原始內容」平滑滑出／滑入動畫
        private void SetLeftPanelsVisible(bool show)
        {
            var dur = TimeSpan.FromMilliseconds(260);
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };

            LeftHostColumn.Width = GridLength.Auto;
            if (show)
            {
                if (LeftPanelsHost.Visibility == Visibility.Visible && LeftPanelsHost.ActualWidth > 100) return;
                LeftPanelsHost.Visibility = Visibility.Visible;
                RightSplitter.Visibility = Visibility.Visible;

                var wAnim = new System.Windows.Media.Animation.DoubleAnimation(0, 566, dur) { EasingFunction = ease, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop };
                wAnim.Completed += (_, _) => LeftPanelsHost.Width = 566;
                LeftPanelsHost.BeginAnimation(WidthProperty, wAnim);
                LeftPanelsSlide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(-50, 0, dur) { EasingFunction = ease });
                LeftPanelsHost.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, dur));
            }
            else
            {
                if (LeftPanelsHost.Visibility != Visibility.Visible) return;
                var wAnim = new System.Windows.Media.Animation.DoubleAnimation(LeftPanelsHost.ActualWidth, 0, dur) { EasingFunction = ease, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop };
                wAnim.Completed += (_, _) => { LeftPanelsHost.Width = 0; LeftPanelsHost.Visibility = Visibility.Collapsed; RightSplitter.Visibility = Visibility.Collapsed; };
                LeftPanelsHost.BeginAnimation(WidthProperty, wAnim);
                LeftPanelsSlide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(0, -50, dur) { EasingFunction = ease });
                LeftPanelsHost.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0, dur));
            }
        }

        // 建立全台灣縣市單選清單（未載入資料時保持空白；選某縣市只顯示該縣市，並連動下方測站地名）
        private void InitializeCountyFilters()
        {
            CountyFilterPanel.Children.Clear();
            selectedCounty = "全部地區";
            if (aqiDataList.Count == 0) return;

            var counts = aqiDataList
                .Where(d => !string.IsNullOrWhiteSpace(d.ResolvedCounty))
                .GroupBy(d => d.ResolvedCounty)
                .ToDictionary(g => g.Key, g => g.Count());

            foreach (string county in new[] { "全部地區" }.Concat(TaiwanCounties))
            {
                int count = county == "全部地區" ? aqiDataList.Count : (counts.TryGetValue(county, out int c) ? c : 0);
                RadioButton rb = new()
                {
                    Content = count > 0 ? $"{county} ({count})" : county,
                    Tag = county,
                    GroupName = "CountyGroup",
                    IsChecked = county == "全部地區",
                    FontSize = 14,
                    FontWeight = FontWeights.Normal,
                    Margin = new Thickness(2, 3, 2, 3),
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                rb.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
                rb.Checked += CountyRadioButton_Checked;
                CountyFilterPanel.Children.Add(rb);
            }
        }

        private void CountyRadioButton_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton rb || rb.Tag is not string county) return;
            selectedCounty = county;
            InitializeStationFilters();
            if (aqiDataList.Count == 0) return;
            UpdateContentText();
            UpdateChart();
            UpdateStatus($"共 {GetFilteredData().Count} 筆資料（{selectedCounty}）");
        }

        // 依目前選取的縣市動態建立「測站地名」單選清單（只顯示該縣市底下的測站）
        private void InitializeStationFilters()
        {
            StationFilterPanel.Children.Clear();
            selectedStation = "全部測站";
            if (aqiDataList.Count == 0) return;

            var countyData = (selectedCounty == "全部地區"
                ? aqiDataList
                : aqiDataList.Where(d => d.ResolvedCounty == selectedCounty)).ToList();

            var groups = countyData
                .Where(d => !string.IsNullOrWhiteSpace(d.sitename))
                .GroupBy(d => d.sitename.Trim())
                .ToList();

            if (groups.Count == 0)
            {
                TextBlock empty = new() { Text = "（此地區無測站資料）", FontSize = 13, Margin = new Thickness(4, 4, 0, 4) };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                StationFilterPanel.Children.Add(empty);
                return;
            }

            foreach (var (name, count) in new[] { ("全部測站", countyData.Count) }.Concat(groups.Select(g => (g.Key, g.Count()))))
            {
                RadioButton rb = new()
                {
                    Content = $"{name} ({count})",
                    Tag = name,
                    GroupName = "StationGroup",
                    IsChecked = name == "全部測站",
                    FontSize = 14,
                    FontWeight = FontWeights.Normal,
                    Margin = new Thickness(2, 3, 2, 3),
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                rb.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
                rb.Checked += StationRadioButton_Checked;
                StationFilterPanel.Children.Add(rb);
            }
        }

        private void StationRadioButton_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton rb || rb.Tag is not string station) return;
            selectedStation = station;
            if (aqiDataList.Count == 0) return;
            UpdateContentText();
            UpdateChart();
            UpdateStatus($"共 {GetFilteredData().Count} 筆資料（{selectedCounty} / {selectedStation}）");
        }

        private static readonly Dictionary<string, string> FieldDisplayNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["aqi"] = "AQI 指標",
            ["o38subindex"] = "O3 (8小時) 副指標",
            ["o3subindex"] = "O3 副指標",
            ["pm25subindex"] = "PM2.5 副指標",
            ["pm10subindex"] = "PM10 副指標",
            ["cosubindex"] = "CO 副指標",
            ["so2subindex"] = "SO2 副指標",
            ["no2subindex"] = "NO2 副指標",
            ["pm2.5"] = "PM2.5",
            ["pm10"] = "PM10",
            ["o3"] = "O3",
            ["o3_8hr"] = "O3 (8hr)",
            ["co"] = "CO",
            ["co_8hr"] = "CO (8hr)",
            ["so2"] = "SO2",
            ["so2_avg"] = "SO2 平均",
            ["no2"] = "NO2",
            ["nox"] = "NOx",
            ["no"] = "NO",
            ["pm2.5_avg"] = "PM2.5 平均",
            ["pm10_avg"] = "PM10 平均",
            ["wind_speed"] = "風速",
            ["wind_direc"] = "風向",
            ["twd97lon"] = "經度 (TWD97)",
            ["twd97lat"] = "緯度 (TWD97)",
            ["twd97_lon"] = "經度 (TWD97)",
            ["twd97_lat"] = "緯度 (TWD97)",
            ["rainfall"] = "雨量",
            ["amb_temp"] = "溫度",
            ["rh"] = "相對濕度"
        };

        // 依載入的資料動態建立下方監測項目 CheckBox（同時支援 aqx_p_149、aqx_p_434 與 aqx_p_432）
        private void InitializeFieldCheckBoxes()
        {
            FieldWrapPanel.Children.Clear();
            if (aqiDataList.Count == 0) return;

            bool isItemFormat = aqiDataList.Any(d => !string.IsNullOrEmpty(d.ItemKey));
            List<(string Key, string Label)> items;

            if (isItemFormat)
            {
                items = aqiDataList
                    .GroupBy(d => d.ItemKey, StringComparer.OrdinalIgnoreCase)
                    .Where(g => !string.IsNullOrEmpty(g.Key))
                    .Select(g =>
                    {
                        var f = g.First();
                        string name = string.IsNullOrWhiteSpace(f.itemname) ? g.Key : f.itemname.Trim();
                        string eng = (f.itemengname ?? "").Trim();
                        string unit = string.IsNullOrWhiteSpace(f.itemunit) ? "" : $" [{f.itemunit.Trim()}]";
                        string label = !string.IsNullOrEmpty(eng) && !name.Equals(eng, StringComparison.OrdinalIgnoreCase)
                            ? $"{name} ({eng}){unit}" : $"{name}{unit}";
                        return (g.Key, label);
                    })
                    .ToList();
            }
            else
            {
                var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "pollutant", "status", "publishtime", "longitude", "latitude", "importdate", "siteid", "itemid", "id" };
                items = aqiDataList
                    .Where(d => d.ExtraFields != null)
                    .SelectMany(d => d.ExtraFields!.Keys)
                    .Where(k => !skip.Contains(k))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Where(k => aqiDataList.Any(d => double.TryParse(d.GetExtraString(k), out _)))
                    .Select(k => (k, FieldDisplayNames.TryGetValue(k, out var label) ? label : k.ToUpperInvariant()))
                    .ToList();
            }

            bool hasPreferred = items.Any(x =>
                x.Key.Equals("aqi", StringComparison.OrdinalIgnoreCase) ||
                x.Key.Equals("PM2.5", StringComparison.OrdinalIgnoreCase) ||
                x.Key.Equals("PM10", StringComparison.OrdinalIgnoreCase));

            for (int i = 0; i < items.Count; i++)
            {
                bool check = hasPreferred
                    ? items[i].Key.Equals("aqi", StringComparison.OrdinalIgnoreCase) ||
                      items[i].Key.Equals("PM2.5", StringComparison.OrdinalIgnoreCase) ||
                      (!items.Any(x => x.Key.Equals("aqi", StringComparison.OrdinalIgnoreCase)) && items[i].Key.Equals("PM10", StringComparison.OrdinalIgnoreCase))
                    : i < 2;

                CheckBox cb = new()
                {
                    Content = new TextBlock { Text = items[i].Label },
                    Tag = items[i].Key,
                    Margin = new Thickness(8, 4, 12, 4),
                    FontSize = 13,
                    IsChecked = check,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                cb.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
                cb.Checked += FieldCheckBox_Changed;
                cb.Unchecked += FieldCheckBox_Changed;
                FieldWrapPanel.Children.Add(cb);
            }
        }

        // 建立日期（年/月/日）與時間（小時）下拉選單
        private void InitializeTimeFilters()
        {
            isUpdatingTimeFilters = true;
            try
            {
                var dates = aqiDataList
                    .Select(d => DateTime.TryParse(d.RecordTime, out DateTime dt) ? dt : (DateTime?)null)
                    .Where(dt => dt.HasValue)
                    .Select(dt => dt!.Value)
                    .ToList();

                DateFilterComboBox.ItemsSource = new[] { "全部日期" }.Concat(dates.Select(d => d.ToString("yyyy-MM-dd")).Distinct().OrderByDescending(s => s)).ToList();
                HourFilterComboBox.ItemsSource = new[] { "全部時間" }.Concat(dates.Select(d => d.ToString("HH:mm")).Distinct().OrderBy(s => s)).ToList();
                DateFilterComboBox.SelectedIndex = 0;
                HourFilterComboBox.SelectedIndex = 0;
            }
            finally
            {
                isUpdatingTimeFilters = false;
            }
        }

        // 依所選縣市、測站、日期與時間篩選資料
        private List<AQIdata> GetFilteredData()
        {
            string? selDate = DateFilterComboBox.SelectedItem as string;
            string? selHour = HourFilterComboBox.SelectedItem as string;
            bool filterDate = !string.IsNullOrEmpty(selDate) && selDate != "全部日期";
            bool filterHour = !string.IsNullOrEmpty(selHour) && selHour != "全部時間";

            return aqiDataList.Where(d =>
                (selectedCounty == "全部地區" || d.ResolvedCounty == selectedCounty) &&
                (selectedStation == "全部測站" || d.sitename.Trim() == selectedStation) &&
                (!filterDate && !filterHour || (DateTime.TryParse(d.RecordTime, out DateTime dt) &&
                    (!filterDate || dt.ToString("yyyy-MM-dd") == selDate) &&
                    (!filterHour || dt.ToString("HH:mm") == selHour)))
            ).ToList();
        }

        // 切換圖表類型 / 日期時間 / 欄位勾選時即時更新圖表
        private void ChartTypeRadioButton_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton rb || rb.Tag is not string type) return;
            selectedChartType = type;
            selectedChartTypeName = rb.Content?.ToString() ?? type;
            if (StatusTextBlock == null) return;

            if (aqiDataList.Count > 0) { UpdateChart(); UpdateStatus($"共 {GetFilteredData().Count} 筆資料"); }
            else StatusTextBlock.Text = $"已切換圖表類型為：{selectedChartTypeName}（尚未載入資料）";
        }

        private void TimeFilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isUpdatingTimeFilters || StatusTextBlock == null || aqiDataList.Count == 0) return;
            UpdateContentText();
            UpdateChart();
            UpdateStatus($"共 {GetFilteredData().Count} 筆資料");
        }

        // 依目前篩選結果（地區／測站／時間）同步更新左側 JSON 或 CSV 內容與格式標題
        private void UpdateContentText()
        {
            var filtered = GetFilteredData();
            ContentFormatHeader.Text = currentFormat == "CSV" ? "資料原始內容（CSV 格式）" : "資料原始內容（JSON 格式）";
            ContentTextBox.Text = currentFormat == "CSV"
                ? ConvertToCsv(filtered)
                : JsonSerializer.Serialize(filtered, _jsonOptions);
        }

        private void FieldCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (aqiDataList.Count == 0) return;
            UpdateChart();
            UpdateStatus($"共 {GetFilteredData().Count} 筆資料");
        }

        // 依勾選欄位、篩選時間與圖表類型更新 LiveCharts 圖表
        private void UpdateChart()
        {
            if (aqiDataList.Count == 0)
            {
                ChartPlaceholder.Visibility = Visibility.Visible;
                AqiChart.AxisX[0].Labels = new List<string>();
                AqiChart.Series = new SeriesCollection();
                return;
            }

            ChartPlaceholder.Visibility = Visibility.Collapsed;
            var data = GetFilteredData();
            bool isItemFormat = data.Any(d => !string.IsNullOrEmpty(d.ItemKey));
            var stations = data.Select(d => d.DisplayName).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
            AqiChart.AxisX[0].Labels = stations;
            AqiChart.AxisX[0].LabelsRotation = stations.Count > 15 ? 45 : 0;
            AqiChart.AxisX[0].Separator.Step = stations.Count > 30 ? Math.Ceiling(stations.Count / 25.0) : 1;

            SeriesCollection series = new();
            foreach (var cb in FieldWrapPanel.Children.OfType<CheckBox>().Where(c => c.IsChecked == true))
            {
                string key = cb.Tag?.ToString() ?? "";
                string title = (cb.Content as TextBlock)?.Text ?? cb.Content?.ToString() ?? key;
                var values = new ChartValues<double>(stations.Select(st =>
                    isItemFormat
                        ? data.FirstOrDefault(d => d.DisplayName == st && d.ItemKey.Equals(key, StringComparison.OrdinalIgnoreCase))?.NumericConcentration ?? 0
                        : data.FirstOrDefault(d => d.DisplayName == st)?.GetExtraNumeric(key) ?? 0));

                series.Add(selectedChartType switch
                {
                    "Column" => new ColumnSeries { Title = title, Values = values },
                    "StackedColumn" => new StackedColumnSeries { Title = title, Values = values },
                    "Scatter" => new ScatterSeries { Title = title, Values = values },
                    _ => new LineSeries { Title = title, Values = values, PointGeometrySize = 6, LineSmoothness = 0.2 }
                });
            }

            AqiChart.Series = series;
            Dispatcher.InvokeAsync(() => AqiChart.Update(true, true), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // 將資料清單轉換為 CSV 文字（同時支援 aqx_p_149 與 data.json / aqx_p_432）
        private static string ConvertToCsv(List<AQIdata> list)
        {
            static string Esc(string? s) =>
                string.IsNullOrEmpty(s) ? "" :
                (s.Contains(',') || s.Contains('"') || s.Contains('\n') || s.Contains('\r')) ? $"\"{s.Replace("\"", "\"\"")}\"" : s;

            var sb = new StringBuilder();
            if (list.Any(d => !string.IsNullOrEmpty(d.ItemKey)))
            {
                sb.AppendLine("siteid,sitename,county,itemid,itemname,itemengname,itemunit,monitordate,concentration");
                foreach (var d in list)
                    sb.AppendLine(string.Join(",", new[] { d.siteid, d.sitename, d.county, d.itemid, d.itemname, d.itemengname, d.itemunit, d.monitordate, d.concentration }.Select(Esc)));
                return sb.ToString();
            }

            var extraKeys = list.Where(d => d.ExtraFields != null).SelectMany(d => d.ExtraFields!.Keys).Distinct().ToList();
            bool hasMonitorDate = list.Any(d => !string.IsNullOrWhiteSpace(d.monitordate));
            var baseCols = hasMonitorDate
                ? new[] { "siteid", "sitename", "county", "monitordate" }
                : new[] { "siteid", "sitename", "county" };

            sb.AppendLine(string.Join(",", baseCols.Concat(extraKeys).Select(Esc)));
            foreach (var d in list)
            {
                var baseVals = hasMonitorDate
                    ? new[] { d.siteid, d.sitename, d.ResolvedCounty, d.monitordate ?? "" }
                    : new[] { d.siteid, d.sitename, d.ResolvedCounty };
                sb.AppendLine(string.Join(",", baseVals.Concat(extraKeys.Select(d.GetExtraString)).Select(Esc)));
            }
            return sb.ToString();
        }

        private void SetLoading(bool loading, string? status = null)
        {
            LoadingOverlay.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
            if (loading)
            {
                GetAqiButton_Json.IsEnabled = false;
                GetAqiButton_CSV.IsEnabled = false;
                if (status != null) StatusTextBlock.Text = status;
            }
            else
            {
                UpdateFormatButtonsState();
            }
        }

        private void UpdateStatus(string prefix)
        {
            string timeText = $"{DateFilterComboBox.SelectedItem ?? "全部日期"} {HourFilterComboBox.SelectedItem ?? "全部時間"}";
            var fields = FieldWrapPanel.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (c.Content as TextBlock)?.Text ?? c.Content?.ToString()).Where(s => !string.IsNullOrEmpty(s));
            string fieldText = fields.Any() ? string.Join("、", fields) : "（無）";
            StatusTextBlock.Text = $"{prefix} | 時間：{timeText} | 圖表：{selectedChartTypeName} | 欄位：{fieldText}";
        }
    }
}
