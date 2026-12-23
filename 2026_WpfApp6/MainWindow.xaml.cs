using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.Win32;
using System.IO;
using System.Net.Http;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace _2026_WpfApp6
{
    public partial class MainWindow : Window
    {
        private readonly string aqiURL =
            "https://data.moenv.gov.tw/api/v2/aqx_p_432?api_key=e75b1660-e564-4107-aad5-a8be1f905dd9&limit=1000&sort=ImportDate desc&format=JSON";

        private static readonly HttpClient _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private List<AQIdata> aqiDataList = new List<AQIdata>();

        // 目前選擇的圖表類型（預設為直條圖）
        private string selectedChartType = "Column";
        private string selectedChartTypeName = "直條圖 (Column)";

        // 可供圖表呈現的數值欄位（Key: AQIdata 屬性名, Value: 顯示中文標籤）
        private readonly Dictionary<string, string> chartFields = new Dictionary<string, string>
        {
            { "aqi", "AQI" },
            { "pm25", "PM2.5" },
            { "pm10", "PM10" },
            { "o3", "O3" },
            { "o3_8hr", "O3 (8hr)" },
            { "co", "CO" },
            { "co_8hr", "CO (8hr)" },
            { "so2", "SO2" },
            { "so2_avg", "SO2 平均" },
            { "no2", "NO2" },
            { "nox", "NOx" },
            { "no", "NO" },
            { "pm25_avg", "PM2.5 平均" },
            { "pm10_avg", "PM10 平均" },
            { "wind_speed", "風速" },
            { "wind_direc", "風向" }
        };

        public MainWindow()
        {
            InitializeComponent();
            UrlTextBox.Text = aqiURL;
            InitializeFieldCheckBoxes();
        }

        /// <summary>
        /// 動態建立所有數值欄位的 CheckBox
        /// </summary>
        private void InitializeFieldCheckBoxes()
        {
            FieldWrapPanel.Children.Clear();

            foreach (var field in chartFields)
            {
                CheckBox cb = new CheckBox
                {
                    Content = field.Value,
                    Tag = field.Key,
                    Margin = new Thickness(8, 4, 12, 4),
                    FontSize = 13,
                    FontWeight = FontWeights.Normal,
                    // 預設勾選 AQI 與 PM2.5
                    IsChecked = (field.Key == "aqi" || field.Key == "pm25")
                };

                cb.Checked += FieldCheckBox_Changed;
                cb.Unchecked += FieldCheckBox_Changed;
                FieldWrapPanel.Children.Add(cb);
            }
        }

        private async void GetAqiButton_Click(object sender, RoutedEventArgs e)
        {
            string url = UrlTextBox.Text.Trim();
            GetAqiButton.IsEnabled = false;
            LoadingOverlay.Visibility = Visibility.Visible;
            StatusTextBlock.Text = "正在讀取 AQI 資料...";

            try
            {
                var result = await GetAQIAsync(url);
                aqiDataList = result.Data;

                // 呈現完整的 JSON 內容（排版後易讀）
                ContentTextBox.Text = result.RawJson;

                // 更新圖表
                UpdateChart();

                // 更新 StatusBar
                StatusTextBlock.Text =
                    $"[{result.Source}] 成功讀取 {aqiDataList.Count} 筆測站資料 | 圖表類型：{selectedChartTypeName} | 目前已選欄位：{GetSelectedFieldNamesText()}";
            }
            catch (Exception ex)
            {
                ContentTextBox.Text = $"讀取發生未預期錯誤：\n{ex.Message}";
                StatusTextBlock.Text = $"讀取失敗：{ex.Message}";
            }
            finally
            {
                LoadingOverlay.Visibility = Visibility.Collapsed;
                GetAqiButton.IsEnabled = true;
            }
        }

        /// <summary>
        /// 優先從網址擷取資料；若失敗且找不到預設 data.json，則跳出提示與檔案對話方塊讓使用者手動選取
        /// </summary>
        private async Task<(List<AQIdata> Data, string RawJson, string Source)> GetAQIAsync(string url)
        {
            string fallbackFilePath = "data.json";

            // 1. 嘗試從 API URL 擷取即時資料
            if (!string.IsNullOrWhiteSpace(url))
            {
                try
                {
                    string responseText = await _httpClient.GetStringAsync(url);

                    // 檢查是否為 JSON 陣列（避免 API 回傳超過上限的錯誤物件或純文字）
                    if (responseText.TrimStart().StartsWith("["))
                    {
                        var list = JsonSerializer.Deserialize<List<AQIdata>>(responseText, _jsonOptions);
                        if (list != null && list.Count > 0)
                        {
                            string prettyJson = JsonSerializer.Serialize(list, _jsonOptions);
                            return (list, prettyJson, "即時 API");
                        }
                    }
                    else
                    {
                        StatusTextBlock.Text = "API 回傳內容非預期陣列（可能超過每日上限），準備讀取預設 data.json...";
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is JsonException)
                {
                    StatusTextBlock.Text = $"API 串接失敗 ({ex.Message})，準備讀取本機 data.json...";
                }
            }

            // 2. 若輸出目錄有預設的 data.json，直接讀取
            if (File.Exists(fallbackFilePath))
            {
                string localJson = await File.ReadAllTextAsync(fallbackFilePath);
                var localList = JsonSerializer.Deserialize<List<AQIdata>>(localJson, _jsonOptions)
                                ?? new List<AQIdata>();
                return (localList, localJson, "本機預設 data.json");
            }

            // 3. 若輸出目錄找不到 data.json，先隱藏讀取中遮罩，跳出提示並開啟檔案對話方塊
            LoadingOverlay.Visibility = Visibility.Collapsed;

            MessageBoxResult result = MessageBox.Show(
                "API 無法連線，且在預設路徑找不到 data.json。\n\n是否手動選取您專案目錄下的 data.json 檔案？",
                "找不到預設檔案",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Information);

            if (result == MessageBoxResult.OK)
            {
                OpenFileDialog openFileDialog = new OpenFileDialog
                {
                    Title = "請選擇 data.json 檔案",
                    Filter = "JSON 檔案 (*.json)|*.json|所有檔案 (*.*)|*.*",
                    FileName = "data.json"
                };

                if (openFileDialog.ShowDialog() == true)
                {
                    string selectedJson = await File.ReadAllTextAsync(openFileDialog.FileName);
                    var selectedList = JsonSerializer.Deserialize<List<AQIdata>>(selectedJson, _jsonOptions)
                                       ?? new List<AQIdata>();

                    return (selectedList, selectedJson, $"手動選取 ({Path.GetFileName(openFileDialog.FileName)})");
                }
            }

            // 若使用者按下取消，拋出例外讓外層 catch 顯示於 StatusBar
            throw new FileNotFoundException("已取消選取本機 data.json 檔案。");
        }

        /// <summary>
        /// 切換圖表類型 RadioButton 事件
        /// </summary>
        private void ChartTypeRadioButton_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton rb && rb.Tag is string chartType)
            {
                selectedChartType = chartType;
                selectedChartTypeName = rb.Content?.ToString() ?? chartType;

                // 防止 InitializeComponent 尚未完成時觸發 NullReferenceException
                if (StatusTextBlock == null) return;

                if (aqiDataList.Count > 0)
                {
                    UpdateChart();
                    StatusTextBlock.Text =
                        $"共 {aqiDataList.Count} 筆資料 | 圖表類型：{selectedChartTypeName} | 目前顯示欄位：{GetSelectedFieldNamesText()}";
                }
                else
                {
                    StatusTextBlock.Text = $"已切換圖表類型為：{selectedChartTypeName}（尚未載入資料）";
                }
            }
        }

        private void FieldCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            // 若尚未載入資料，僅更新 StatusBar
            if (aqiDataList.Count == 0)
            {
                StatusTextBlock.Text = $"已更新顯示欄位選擇：{GetSelectedFieldNamesText()}（尚未載入資料）";
                return;
            }

            UpdateChart();
            StatusTextBlock.Text =
                $"共 {aqiDataList.Count} 筆資料 | 圖表類型：{selectedChartTypeName} | 目前顯示欄位：{GetSelectedFieldNamesText()}";
        }

        /// <summary>
        /// 依據勾選的 CheckBox 與選擇的圖表類型動態更新 LiveCharts 圖表
        /// </summary>
        private void UpdateChart()
        {
            if (aqiDataList.Count == 0)
            {
                AqiChart.Series = new SeriesCollection();
                return;
            }

            // X 軸顯示測站名稱
            AqiChart.AxisX[0].Labels = aqiDataList.Select(d => d.sitename).ToList();

            var selectedCheckBoxes = FieldWrapPanel.Children
                .OfType<CheckBox>()
                .Where(cb => cb.IsChecked == true)
                .ToList();

            SeriesCollection seriesCollection = new SeriesCollection();

            foreach (var cb in selectedCheckBoxes)
            {
                string fieldKey = cb.Tag?.ToString() ?? string.Empty;
                string fieldTitle = cb.Content?.ToString() ?? fieldKey;

                var values = new ChartValues<double>(
                    aqiDataList.Select(item => item.GetNumericValue(fieldKey))
                );

                // 依據選擇的圖表類型建立對應的 Series
                Series series = selectedChartType switch
                {
                    "Column" => new ColumnSeries
                    {
                        Title = fieldTitle,
                        Values = values
                    },
                    "StackedColumn" => new StackedColumnSeries
                    {
                        Title = fieldTitle,
                        Values = values
                    },
                    "Scatter" => new ScatterSeries
                    {
                        Title = fieldTitle,
                        Values = values
                    },
                    _ => new LineSeries
                    {
                        Title = fieldTitle,
                        Values = values,
                        PointGeometrySize = 6,
                        LineSmoothness = 0.2
                    }
                };

                seriesCollection.Add(series);
            }

            AqiChart.Series = seriesCollection;
        }

        private string GetSelectedFieldNamesText()
        {
            var names = FieldWrapPanel.Children
                .OfType<CheckBox>()
                .Where(cb => cb.IsChecked == true)
                .Select(cb => cb.Content?.ToString())
                .Where(name => !string.IsNullOrEmpty(name))
                .ToList();

            return names.Count > 0 ? string.Join("、", names) : "（無）";
        }
    }
}