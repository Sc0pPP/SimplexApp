using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SimplexApp
{
    public enum GoalKind { Max, Min }

    public class SimplexTask
    {
        public GoalKind Goal;
        public double[] C;      // коэффициенты целевой функции (n)
        public double[][] A;    // матрица ограничений (m x n)
        public double[] B;      // свободные члены (m), b >= 0
        public int Vars => C.Length;
        public int Constr => B.Length;
    }

    public class SimplexResult
    {
        public bool Solved;     // найден оптимальный план
        public bool Unbounded;  // целевая функция не ограничена
        public double[] X = Array.Empty<double>();   // оптимальный план (исходные переменные)
        public double F;                             // оптимальное значение целевой функции
        public double[] Used = Array.Empty<double>(); // израсходовано ресурсов по ограничениям
        public double[] Left = Array.Empty<double>(); // остатки ресурсов
    }

    public static class SimplexSolver
    {
        private const double Eps = 1e-9;
        private const int MaxIter = 200;

        // Решает ЗЛП max c·x (или min) при A·x <= b, x >= 0, b >= 0
        // симплекс-методом с табличным пересчётом; ход решения пишется в log.
        public static SimplexResult Solve(SimplexTask task, StringBuilder log)
        {
            int n = task.Vars, m = task.Constr;

            log.AppendLine("=== 1. Математическая модель ===");
            log.AppendLine("F = " + string.Join(" + ", task.C.Select((c, j) => N(c) + "·x" + (j + 1)))
                + "   →   " + (task.Goal == GoalKind.Max ? "max" : "min"));
            for (int i = 0; i < m; i++)
                log.AppendLine(string.Join(" + ", task.A[i].Select((a, j) => N(a) + "·x" + (j + 1)))
                    + " ≤ " + N(task.B[i]));
            log.AppendLine("xj ≥ 0,  j = 1…" + n);
            log.AppendLine();

            // задача на минимум сводится к задаче на максимум
            double[] c = task.C.Select(v => task.Goal == GoalKind.Min ? -v : v).ToArray();
            if (task.Goal == GoalKind.Min)
            {
                log.AppendLine("Задача на минимум: сводим к задаче на максимум (F' = -F).");
                log.AppendLine();
            }

            log.AppendLine("=== 2. Каноническая форма ===");
            for (int i = 0; i < m; i++)
                log.AppendLine(string.Join(" + ", task.A[i].Select((a, j) => N(a) + "·x" + (j + 1)))
                    + " + x" + (n + i + 1) + " = " + N(task.B[i]));
            log.AppendLine("x" + (n + 1) + "…x" + (n + m) + " — балансовые (остаточные) переменные, все xj ≥ 0.");
            log.AppendLine();

            // симплекс-таблица: m строк, n + m столбцов (A | E)
            int cols = n + m;
            var T = new double[m][];
            for (int i = 0; i < m; i++)
            {
                T[i] = new double[cols];
                for (int j = 0; j < n; j++) T[i][j] = task.A[i][j];
                T[i][n + i] = 1.0;
            }
            var rhs = (double[])task.B.Clone();
            var F = new double[cols];
            for (int j = 0; j < n; j++) F[j] = -c[j];
            double Fval = 0.0;
            var basis = Enumerable.Range(n, m).ToArray();

            log.AppendLine("=== 3. Итерации симплекс-метода ===");
            log.AppendLine("Начальный базис: " + string.Join(", ", basis.Select(b => "x" + (b + 1))) + ".");
            log.AppendLine();

            int iter = 0;
            while (true)
            {
                if (++iter > MaxIter)
                {
                    log.AppendLine("Достигнут лимит итераций (" + MaxIter + ") — возможно зацикливание из-за вырождения.");
                    return new SimplexResult();
                }

                // выбор ведущего столбца: наибольший по модулю отрицательный элемент F-строки
                int pc = -1;
                double best = -Eps;
                for (int j = 0; j < cols; j++)
                    if (F[j] < best) { best = F[j]; pc = j; }

                PrintTable(log, iter, T, rhs, F, Fval, basis, n, m, pc);

                if (pc < 0)
                {
                    log.AppendLine("В F-строке нет отрицательных элементов → план оптимален.");
                    break;
                }
                log.AppendLine("Ведущий столбец: x" + (pc + 1)
                    + " (наибольший по модулю отрицательный элемент F-строки: " + N(F[pc]) + ").");

                // выбор ведущей строки: минимальное симплексное отношение
                int pr = -1;
                double minR = double.MaxValue;
                var ratios = new string[m];
                for (int i = 0; i < m; i++)
                {
                    if (T[i][pc] > Eps)
                    {
                        double r = rhs[i] / T[i][pc];
                        ratios[i] = N(r);
                        if (r < minR - Eps) { minR = r; pr = i; }
                    }
                    else ratios[i] = "—";
                }
                log.AppendLine("Симплексные отношения: " + string.Join("; ",
                    Enumerable.Range(0, m).Select(i => "строка x" + (basis[i] + 1) + " = " + ratios[i])) + ".");

                if (pr < 0)
                {
                    log.AppendLine("В ведущем столбце нет положительных элементов → целевая функция не ограничена.");
                    return new SimplexResult { Unbounded = true };
                }
                log.AppendLine("Ведущая строка: x" + (basis[pr] + 1)
                    + " (минимальное симплексное отношение: " + N(minR) + ").");
                log.AppendLine("Пересчёт по методу Жордана–Гаусса; в базис вводится x" + (pc + 1)
                    + ", выводится x" + (basis[pr] + 1) + ".");
                log.AppendLine();

                Jordan(T, rhs, F, ref Fval, pr, pc);
                basis[pr] = pc;
            }

            // оптимальный план
            var res = new SimplexResult { Solved = true };
            res.X = new double[n];
            for (int i = 0; i < m; i++)
                if (basis[i] < n) res.X[basis[i]] = Clean(rhs[i]);
            res.F = 0.0;
            for (int j = 0; j < n; j++) res.F += task.C[j] * res.X[j];
            res.Used = new double[m];
            res.Left = new double[m];
            for (int i = 0; i < m; i++)
            {
                for (int j = 0; j < n; j++) res.Used[i] += task.A[i][j] * res.X[j];
                res.Left[i] = task.B[i] - res.Used[i];
            }

            log.AppendLine();
            log.AppendLine("=== 4. Ответ ===");
            log.AppendLine("Оптимальный план: " + string.Join(", ", res.X.Select((x, j) => "x" + (j + 1) + " = " + N(x))));
            log.AppendLine((task.Goal == GoalKind.Max ? "Fmax" : "Fmin") + " = " + N(res.F));
            log.AppendLine("Проверка ограничений:");
            for (int i = 0; i < m; i++)
                log.AppendLine("  (" + (i + 1) + ") " + N(res.Used[i]) + " ≤ " + N(task.B[i]) + " — "
                    + (Math.Abs(res.Left[i]) < 1e-7
                        ? "ресурс израсходован полностью"
                        : "остаток ресурса: " + N(res.Left[i])));
            log.AppendLine("Проверка целевой функции: F = "
                + string.Join(" + ", task.C.Select((cc, j) => N(cc) + "·" + N(res.X[j])))
                + " = " + N(res.F));
            return res;
        }

        // строка-заголовок для панели результатов
        public static string Summary(SimplexTask task, SimplexResult res)
        {
            return "X* = (" + string.Join("; ", res.X.Select(N)) + "),   "
                + (task.Goal == GoalKind.Max ? "Fmax" : "Fmin") + " = " + N(res.F);
        }

        // компактный формат числа: целые — без дробной части
        public static string N(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return v.ToString(CultureInfo.InvariantCulture);
            if (Math.Abs(v) < 1e-9) return "0";
            double r = Math.Round(v, 6);
            if (Math.Abs(v - r) < 1e-9) return r.ToString("0.######", CultureInfo.InvariantCulture);
            return v.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static void PrintTable(StringBuilder log, int iter, double[][] T, double[] rhs,
            double[] F, double Fval, int[] basis, int n, int m, int pc)
        {
            int cols = n + m;

            var w = new int[cols];
            for (int j = 0; j < cols; j++)
            {
                w[j] = ("x" + (j + 1)).Length;
                for (int i = 0; i < m; i++) w[j] = Math.Max(w[j], N(T[i][j]).Length);
                w[j] = Math.Max(w[j], N(F[j]).Length);
                w[j]++;
            }
            int wb = "b".Length;
            for (int i = 0; i < m; i++) wb = Math.Max(wb, N(rhs[i]).Length);
            wb = Math.Max(wb, N(Fval).Length);
            wb++;

            bool withR = pc >= 0; // столбец симплексных отношений для выбранного ведущего столбца
            int wr = "отношение".Length;
            if (withR)
                for (int i = 0; i < m; i++)
                    wr = Math.Max(wr, (T[i][pc] > Eps ? N(rhs[i] / T[i][pc]) : "—").Length);
            wr++;

            var head = new StringBuilder("Базис | ");
            for (int j = 0; j < cols; j++) head.Append(("x" + (j + 1)).PadLeft(w[j])).Append(" | ");
            head.Append("b".PadLeft(wb));
            if (withR) head.Append(" | ").Append("отношение".PadLeft(wr));

            string line = new string('-', head.Length);
            log.AppendLine("--- Симплекс-таблица №" + iter + (iter == 1 ? " (начальный план)" : "") + " ---");
            log.AppendLine(head.ToString());
            log.AppendLine(line);

            for (int i = 0; i < m; i++)
            {
                var row = new StringBuilder(("x" + (basis[i] + 1)).PadRight(5)).Append(" | ");
                for (int j = 0; j < cols; j++) row.Append(N(T[i][j]).PadLeft(w[j])).Append(" | ");
                row.Append(N(rhs[i]).PadLeft(wb));
                if (withR)
                    row.Append(" | ").Append((T[i][pc] > Eps ? N(rhs[i] / T[i][pc]) : "—").PadLeft(wr));
                log.AppendLine(row.ToString());
            }

            var frow = new StringBuilder("F".PadRight(5)).Append(" | ");
            for (int j = 0; j < cols; j++) frow.Append(N(F[j]).PadLeft(w[j])).Append(" | ");
            frow.Append(N(Fval).PadLeft(wb));
            if (withR) frow.Append(" | ").Append("".PadLeft(wr));
            log.AppendLine(frow.ToString());
            log.AppendLine(line);
        }

        // шаг Жордана–Гаусса с ведущим элементом (pr, pc)
        private static void Jordan(double[][] T, double[] rhs, double[] F, ref double Fval, int pr, int pc)
        {
            int m = T.Length, cols = F.Length;
            double p = T[pr][pc];

            for (int j = 0; j < cols; j++) T[pr][j] = Clean(T[pr][j] / p);
            rhs[pr] = Clean(rhs[pr] / p);

            for (int i = 0; i < m; i++)
            {
                if (i == pr) continue;
                double f = T[i][pc];
                if (Math.Abs(f) < Eps) continue;
                for (int j = 0; j < cols; j++) T[i][j] = Clean(T[i][j] - f * T[pr][j]);
                rhs[i] = Clean(rhs[i] - f * rhs[pr]);
            }

            double ff = F[pc];
            if (Math.Abs(ff) < Eps) return;
            for (int j = 0; j < cols; j++) F[j] = Clean(F[j] - ff * T[pr][j]);
            Fval = Clean(Fval - ff * rhs[pr]);
        }

        private static double Clean(double v) => Math.Abs(v) < 1e-10 ? 0.0 : v;
    }
}
