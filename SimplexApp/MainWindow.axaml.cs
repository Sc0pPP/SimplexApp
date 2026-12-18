using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace SimplexApp
{
    public partial class MainWindow : Window
    {
        private TextBox[] _obj = Array.Empty<TextBox>();
        private TextBox[][] _a = Array.Empty<TextBox[]>();
        private TextBox[] _b = Array.Empty<TextBox>();
        private TextBlock _goalSuffix;

        public MainWindow()
        {
            InitializeComponent();
            RebuildInput();
            FillExampleData();
        }

        // ==================== построение полей ввода ====================
        private void RebuildInput()
        {
            if (PnlObj == null || GridA == null || CmbVars == null || CmbConstr == null) return;
            int n = Cnt(CmbVars);
            int m = Cnt(CmbConstr);

            _obj = new TextBox[n];
            _a = new TextBox[m][];
            _b = new TextBox[m];

            // строка целевой функции: [ ]·x1 + [ ]·x2 → max
            PnlObj.Children.Clear();
            PnlObj.Children.Add(CellLabel("F = "));
            for (int j = 0; j < n; j++)
            {
                _obj[j] = MakeBox();
                PnlObj.Children.Add(_obj[j]);
                PnlObj.Children.Add(CellLabel("·x" + (j + 1) + (j < n - 1 ? "  +" : "")));
            }
            _goalSuffix = CellLabel("   → " + GoalName());
            PnlObj.Children.Add(_goalSuffix);

            // матрица ограничений: [a11]·x1 + … ≤ [b1]
            GridA.Children.Clear();
            GridA.ColumnDefinitions.Clear();
            GridA.RowDefinitions.Clear();
            for (int j = 0; j < n + 2; j++) GridA.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            for (int i = 0; i < m; i++) GridA.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            for (int i = 0; i < m; i++)
            {
                _a[i] = new TextBox[n];
                for (int j = 0; j < n; j++)
                {
                    _a[i][j] = MakeBox();
                    GridA.Children.Add(_a[i][j]);
                    Grid.SetRow(_a[i][j], i);
                    Grid.SetColumn(_a[i][j], j);
                }
                var sign = CellLabel(" ≤ ");
                GridA.Children.Add(sign);
                Grid.SetRow(sign, i);
                Grid.SetColumn(sign, n);
                _b[i] = MakeBox(72);
                GridA.Children.Add(_b[i]);
                Grid.SetRow(_b[i], i);
                Grid.SetColumn(_b[i], n + 1);
            }
        }

        private TextBox MakeBox(double width = 56)
        {
            var tb = new TextBox { Width = width, Margin = new Thickness(0, 0, 4, 6) };
            tb.TextChanged += Box_TextChanged;
            return tb;
        }

        private static TextBlock CellLabel(string text)
            => new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 6) };

        // подсветка некорректного ввода
        private void Box_TextChanged(object sender, TextChangedEventArgs e)
        {
            var tb = (TextBox)sender;
            bool ok = string.IsNullOrWhiteSpace(tb.Text)
                || double.TryParse(tb.Text.Trim().Replace(',', '.'),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out _);
            tb.BorderBrush = ok ? null : SolidColorBrush.Parse("#D9534F");
        }

        // ==================== изменение параметров ====================
        private void Counts_Changed(object sender, SelectionChangedEventArgs e) => RebuildInput();

        private void CmbGoal_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_goalSuffix != null) _goalSuffix.Text = "   → " + GoalName();
        }

        private string GoalName() => CmbGoal == null || CmbGoal.SelectedIndex == 0 ? "max" : "min";

        private static int Cnt(ComboBox cmb) => int.Parse(((ComboBoxItem)cmb.SelectedItem).Content.ToString());

        // ==================== заполнение данными ====================
        private void FillExampleData()
        {
            // задача из методички: max F = 30x1 + 20x2
            SetData(
                new[] { 30.0, 20.0 },
                new[] { new[] { 2.0, 1.0 }, new[] { 1.0, 1.0 }, new[] { 1.0, 4.0 } },
                new[] { 100.0, 60.0, 180.0 });
        }

        private void SetData(double[] c, double[][] a, double[] b)
        {
            for (int j = 0; j < c.Length && j < _obj.Length; j++) _obj[j].Text = SimplexSolver.N(c[j]);
            for (int i = 0; i < a.Length && i < _a.Length; i++)
                for (int j = 0; j < a[i].Length && j < _a[i].Length; j++)
                    _a[i][j].Text = SimplexSolver.N(a[i][j]);
            for (int i = 0; i < b.Length && i < _b.Length; i++) _b[i].Text = SimplexSolver.N(b[i]);
        }

        // ==================== кнопка РЕШИТЬ ====================
        private void BtnSolve_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var task = ReadTask();
                var log = new StringBuilder();
                var res = SimplexSolver.Solve(task, log);
                TxtOut.Text = log.ToString();
                TxtHeader.Text = res.Solved ? SimplexSolver.Summary(task, res)
                    : res.Unbounded ? "целевая функция не ограничена"
                    : "решение не найдено";
                if (res.Solved) Status("Оптимальный план найден.");
                else Status("Оптимального плана нет — см. журнал решения.", true);
            }
            catch (Exception ex) { Status(ex.Message, true); }
        }

        private SimplexTask ReadTask()
        {
            int n = _obj.Length, m = _b.Length;

            var c = new double[n];
            for (int j = 0; j < n; j++) c[j] = ParseCell(_obj[j].Text, "коэффициент F при x" + (j + 1));

            var a = new double[m][];
            for (int i = 0; i < m; i++)
            {
                a[i] = new double[n];
                for (int j = 0; j < n; j++)
                    a[i][j] = ParseCell(_a[i][j].Text,
                        "коэффициент при x" + (j + 1) + " в ограничении " + (i + 1));
            }

            var b = new double[m];
            for (int i = 0; i < m; i++)
            {
                b[i] = ParseCell(_b[i].Text, "свободный член ограничения " + (i + 1));
                if (b[i] < 0)
                    throw new ArgumentException("Свободный член ограничения " + (i + 1)
                        + " должен быть ≥ 0 (ограничения вида «≤» с неотрицательными ресурсами).");
            }

            return new SimplexTask
            {
                Goal = CmbGoal.SelectedIndex == 0 ? GoalKind.Max : GoalKind.Min,
                C = c,
                A = a,
                B = b
            };
        }

        private static double ParseCell(string s, string what)
        {
            if (string.IsNullOrWhiteSpace(s))
                throw new FormatException("Не заполнено поле: " + what + ".");
            if (!double.TryParse(s.Trim().Replace(',', '.'),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                throw new FormatException("Некорректное значение (" + what + "): «" + s + "». Введите число.");
            return v;
        }

        // ==================== кнопка ОЧИСТИТЬ ====================
        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            foreach (var tb in _obj) tb.Text = "";
            foreach (var row in _a) foreach (var tb in row) tb.Text = "";
            foreach (var tb in _b) tb.Text = "";
            TxtOut.Text = "Введите данные задачи и нажмите «Решить».";
            TxtHeader.Text = "расчёт не выполнен";
            Status("");
        }

        // ==================== пример из задания ====================
        private void BtnExample_Click(object sender, RoutedEventArgs e)
        {
            CmbVars.SelectedIndex = 0;
            CmbConstr.SelectedIndex = 2;
            CmbGoal.SelectedIndex = 0;
            RebuildInput();
            FillExampleData();
            TxtOut.Text = "Загружена задача из методички: max F = 30·x1 + 20·x2 при трёх ограничениях. Нажмите «Решить».";
            TxtHeader.Text = "расчёт не выполнен";
            Status("Пример из задания загружен.");
        }

        // ==================== сохранение / загрузка задачи (JSON) ====================
        private class SimplexTaskDto
        {
            [JsonPropertyName("goal")] public string Goal { get; set; }
            [JsonPropertyName("c")] public List<double> C { get; set; }
            [JsonPropertyName("a")] public List<List<double>> A { get; set; }
            [JsonPropertyName("b")] public List<double> B { get; set; }
        }

        private async void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var task = ReadTask(); // перед сохранением проверяем корректность
                var dto = new SimplexTaskDto
                {
                    Goal = task.Goal == GoalKind.Min ? "min" : "max",
                    C = task.C.ToList(),
                    A = task.A.Select(r => r.ToList()).ToList(),
                    B = task.B.ToList()
                };

                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Сохранить задачу",
                    SuggestedFileName = "zlp_task.json",
                    DefaultExtension = "json",
                    FileTypeChoices = new[] { new FilePickerFileType("Задача ЗЛП (JSON)") { Patterns = new[] { "*.json" } } }
                });
                if (file == null) return;

                await using (var stream = await file.OpenWriteAsync())
                    await JsonSerializer.SerializeAsync(stream, dto, new JsonSerializerOptions { WriteIndented = true });

                Status("Сохранено: " + file.Name);
            }
            catch (Exception ex) { Status("Ошибка сохранения: " + ex.Message, true); }
        }

        private async void BtnLoad_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Загрузить задачу",
                    AllowMultiple = false,
                    FileTypeFilter = new[] { new FilePickerFileType("Задача ЗЛП (JSON)") { Patterns = new[] { "*.json" } } }
                });
                var file = picked.FirstOrDefault();
                if (file == null) return;

                string json;
                await using (var stream = await file.OpenReadAsync())
                using (var reader = new StreamReader(stream))
                    json = await reader.ReadToEndAsync();

                var dto = JsonSerializer.Deserialize<SimplexTaskDto>(json);
                ValidateDto(dto);

                CmbVars.SelectedIndex = dto.C.Count - 2;
                CmbConstr.SelectedIndex = dto.B.Count - 1;
                CmbGoal.SelectedIndex = string.Equals(dto.Goal, "min", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                RebuildInput();
                SetData(dto.C.ToArray(), dto.A.Select(r => r.ToArray()).ToArray(), dto.B.ToArray());

                TxtOut.Text = "Задача загружена из файла. Нажмите «Решить».";
                TxtHeader.Text = "расчёт не выполнен";
                Status("Загружено: " + file.Name);
            }
            catch (Exception ex) { Status("Ошибка загрузки: " + ex.Message, true); }
        }

        private static void ValidateDto(SimplexTaskDto dto)
        {
            if (dto == null || dto.C == null || dto.A == null || dto.B == null)
                throw new FormatException("Файл не содержит данных задачи.");
            if (dto.C.Count < 2 || dto.C.Count > 8)
                throw new FormatException("Число переменных в файле должно быть от 2 до 8.");
            if (dto.B.Count < 1 || dto.B.Count > 8 || dto.A.Count != dto.B.Count)
                throw new FormatException("Некорректное число ограничений в файле.");
            foreach (var row in dto.A)
                if (row == null || row.Count != dto.C.Count)
                    throw new FormatException("Размерность матрицы ограничений не совпадает с числом переменных.");
        }

        // ==================== экспорт результата (CSV) ====================
        private async void BtnExport_Click(object sender, RoutedEventArgs e)
        {
            if (TxtHeader.Text == "расчёт не выполнен")
            { Status("Сначала нажмите «Решить».", true); return; }

            try
            {
                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Экспорт результата",
                    SuggestedFileName = "zlp_results.csv",
                    DefaultExtension = "csv",
                    FileTypeChoices = new[] { new FilePickerFileType("Excel CSV") { Patterns = new[] { "*.csv" } } }
                });
                if (file == null) return;

                await using (var stream = await file.OpenWriteAsync())
                await using (var writer = new StreamWriter(stream, new UTF8Encoding(true)))
                    await writer.WriteAsync(BuildCsv(TxtHeader.Text, TxtOut.Text));

                Status("Сохранено: " + file.Name);
            }
            catch (Exception ex) { Status("Ошибка экспорта: " + ex.Message, true); }
        }

        // таблица «Показатель;Значение», открывается в Excel
        private static string BuildCsv(string header, string text)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Результат;" + Csv(header));
            foreach (var raw in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("===") || line.StartsWith("---")) continue;
                int eq = line.IndexOf('=');
                if (eq >= 0)
                    sb.AppendLine(Csv(line.Substring(0, eq).Trim()) + ";" + Csv(line.Substring(eq + 1).Trim()));
                else
                    sb.AppendLine(Csv(line) + ";");
            }
            return sb.ToString();
        }

        private static string Csv(string s)
            => s.Contains(";") ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

        // ==================== вспомогательное ====================
        private void Status(string text, bool error = false)
        {
            TxtStatus.Text = text;
            TxtStatus.Foreground = error ? Brushes.IndianRed : Brushes.SeaGreen;
        }
    }
}
