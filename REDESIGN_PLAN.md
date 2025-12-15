# План переделки архитектуры распределённого метода

## Понимание задачи

**Текущая (неправильная) архитектура:**
- Координатор распределяет строки по нескольким воркерам
- Каждая итерация требует HTTP запросов между воркерами
- Много сетевых задержек

**Правильная архитектура:**
- Координатор отправляет **ВСЮ задачу на ОДИН воркер**
- Воркер использует **многопоточность (threads)** для параллельной обработки
- Синхронизация между потоками на одном компьютере (быстро!)
- Нет сетевых задержек между итерациями

---

## План переделки

### Этап 1: Изменение координатора (SLAU.Server)

#### 1.1. Упростить метод SolveSystem
**Текущее:** Распределяет по нескольким воркерам
**Новое:** Отправляет задачу на один воркер

```csharp
[HttpPost("solve")]
public async Task<IActionResult> SolveSystem([FromBody] SolveRequest request)
{
    // Валидация...
    
    // Выбираем ОДИН воркер (например, первый доступный)
    NodeInfo? selectedWorker = workers.FirstOrDefault();
    if (selectedWorker == null)
        return BadRequest(new { error = "Нет доступных воркеров" });
    
    // Отправляем ВСЮ задачу на выбранный воркер
    using var httpClient = new HttpClient();
    var response = await httpClient.PostAsJsonAsync(
        $"{selectedWorker.FullUrl}/api/Computation/solve-distributed",
        new { Matrix = request.Matrix, FreeTerms = request.FreeTerms });
    
    var result = await response.Content.ReadFromJsonAsync<SolveResponse>();
    return Ok(result);
}
```

**Изменения:**
- Убрать использование `DistributedGaussianSolver` из координатора
- Отправлять задачу напрямую на один воркер
- Воркер сам решает, используя многопоточность

**Файлы:**
- `SLAU.Server/Controllers/CoordinatorController.cs`

**Сложность:** Низкая
**Время:** 1-2 часа

---

### Этап 2: Создание многопоточного решателя на воркере

#### 2.1. Создать класс ThreadedGaussianSolver
**Назначение:** Многопоточная реализация метода Гаусса

**Локация:** `SLAU.Shared/Services/ThreadedGaussianSolver.cs`

**Основные компоненты:**

```csharp
public class ThreadedGaussianSolver
{
    private readonly int _threadCount;
    private readonly Matrix _matrix;
    private readonly double[] _freeTerms;
    private readonly object _lockObject = new object();
    private readonly bool[] _processedRows;
    
    public ThreadedGaussianSolver(LinearSystem system, int threadCount = 0)
    {
        _matrix = system.CoefficientMatrix.Clone();
        _freeTerms = (double[])system.FreeTerms.Clone();
        _threadCount = threadCount > 0 ? threadCount : Environment.ProcessorCount;
        _processedRows = new bool[system.Size];
    }
    
    public (double[] solution, long elapsedMs) Solve()
    {
        var stopwatch = Stopwatch.StartNew();
        int size = _matrix.Rows;
        var pivotSequence = new List<PivotEntry>();
        
        // Прямой ход с многопоточностью
        for (int k = 0; k < size - 1; k++)
        {
            // 1. Поиск pivot (параллельно по потокам)
            var pivot = FindPivotParallel(k);
            
            // 2. Перестановка строк (если нужно)
            if (pivot.RowIndex != k)
            {
                SwapRows(k, pivot.RowIndex);
            }
            
            // 3. Применение итерации (параллельно по потокам)
            ApplyIterationParallel(k, pivot.Value);
            
            pivotSequence.Add(new PivotEntry(k, pivot.RowIndex, ...));
        }
        
        // Обратный ход (можно тоже распараллелить)
        var solution = BackSubstitution(pivotSequence, size);
        
        stopwatch.Stop();
        return (solution, stopwatch.ElapsedMilliseconds);
    }
    
    private PivotInfo FindPivotParallel(int column)
    {
        // Параллельный поиск максимального элемента в столбце
        double maxAbs = 0;
        int maxRow = column;
        object lockObj = new object();
        
        Parallel.For(column, _matrix.Rows, i =>
        {
            if (_processedRows[i]) return;
            
            double value = _matrix[i, column];
            double absValue = Math.Abs(value);
            
            lock (lockObj)
            {
                if (absValue > maxAbs)
                {
                    maxAbs = absValue;
                    maxRow = i;
                }
            }
        });
        
        return new PivotInfo(maxRow, _matrix[maxRow, column]);
    }
    
    private void ApplyIterationParallel(int pivotColumn, double pivotValue)
    {
        // Параллельная обработка строк
        int size = _matrix.Rows;
        
        Parallel.For(pivotColumn + 1, size, i =>
        {
            if (_processedRows[i]) return;
            
            double factor = _matrix[i, pivotColumn] / pivotValue;
            
            // Обработка строки
            for (int j = pivotColumn; j < size; j++)
            {
                _matrix[i, j] -= factor * _matrix[pivotColumn, j];
            }
            _freeTerms[i] -= factor * _freeTerms[pivotColumn];
        });
        
        _processedRows[pivotColumn] = true;
    }
}
```

**Особенности:**
- Использует `Parallel.For` для параллельной обработки
- Синхронизация через `lock` для критических секций
- Все вычисления на одном воркере (нет сетевых задержек)

**Сложность:** Средняя
**Время:** 3-4 часа

---

#### 2.2. Добавить endpoint на воркере
**Новый endpoint:** `/api/Computation/solve-distributed`

```csharp
[HttpPost("solve-distributed")]
public async Task<IActionResult> SolveDistributed([FromBody] SolveRequest request)
{
    try
    {
        var system = new LinearSystem(
            Matrix.FromJaggedArray(request.Matrix),
            request.FreeTerms
        );
        
        // Используем многопоточный решатель
        var solver = new ThreadedGaussianSolver(system);
        var (solution, elapsedMs) = solver.Solve();
        
        var error = system.CalculateError(solution);
        
        return Ok(new
        {
            success = true,
            solution = solution,
            elapsedMs = elapsedMs,
            error = error
        });
    }
    catch (Exception ex)
    {
        return BadRequest(new { error = ex.Message });
    }
}
```

**Файлы:**
- `SLAU.Worker/Controllers/ComputationController.cs`

**Сложность:** Низкая
**Время:** 30 минут

---

### Этап 3: Обновление клиента

#### 3.1. Упростить вызов распределённого метода
**Текущее:** Клиент вызывает координатор, который распределяет по воркерам
**Новое:** Клиент вызывает координатор, который отправляет на один воркер

**Изменения минимальны:**
- Клиент продолжает вызывать `/api/Coordinator/solve`
- Координатор сам выбирает воркер и отправляет задачу
- Клиент не знает о внутренних изменениях

**Файлы:**
- `SLAU.Client/ViewModels/MainViewModel.cs` (минимальные изменения)

**Сложность:** Низкая
**Время:** 15 минут

---

### Этап 4: Удаление старого кода

#### 4.1. Удалить неиспользуемые компоненты
**Удалить:**
- `DistributedGaussianSolver` (старая реализация)
- Методы поиска pivot через HTTP
- Методы итерации через HTTP
- Старые DTO для распределения по воркерам

**Оставить:**
- `GaussianElimination` (линейный метод)
- `ThreadedGaussianSolver` (новый многопоточный метод)
- Базовые DTO

**Файлы для удаления/изменения:**
- `SLAU.Shared/Services/DistributedGaussianSolver.cs` → удалить или переименовать
- `SLAU.Worker/Controllers/ComputationController.cs` → удалить старые endpoints
- `SLAU.Shared/DTOs/DistributedTaskDto.cs` → упростить или удалить

**Сложность:** Низкая
**Время:** 1 час

---

## Детальный план реализации

### Шаг 1: Создать ThreadedGaussianSolver (3-4 часа)

1. **Создать файл** `SLAU.Shared/Services/ThreadedGaussianSolver.cs`
2. **Реализовать базовую структуру:**
   - Конструктор с параметрами
   - Метод `Solve()`
   - Приватные методы для операций

3. **Реализовать параллельный поиск pivot:**
   ```csharp
   private PivotInfo FindPivotParallel(int column)
   {
       double maxAbs = 0;
       int maxRow = column;
       object lockObj = new object();
       
       Parallel.For(column, _matrix.Rows, i =>
       {
           if (_processedRows[i]) return;
           
           double value = _matrix[i, column];
           double absValue = Math.Abs(value);
           
           lock (lockObj)
           {
               if (absValue > maxAbs)
               {
                   maxAbs = absValue;
                   maxRow = i;
               }
           }
       });
       
       return new PivotInfo(maxRow, _matrix[maxRow, column]);
   }
   ```

4. **Реализовать параллельное применение итерации:**
   ```csharp
   private void ApplyIterationParallel(int pivotColumn, double pivotValue)
   {
       int size = _matrix.Rows;
       
       Parallel.For(pivotColumn + 1, size, i =>
       {
           if (_processedRows[i]) return;
           
           double factor = _matrix[i, pivotColumn] / pivotValue;
           
           for (int j = pivotColumn; j < size; j++)
           {
               _matrix[i, j] -= factor * _matrix[pivotColumn, j];
           }
           _freeTerms[i] -= factor * _freeTerms[pivotColumn];
       });
       
       _processedRows[pivotColumn] = true;
   }
   ```

5. **Реализовать обратный ход:**
   ```csharp
   private double[] BackSubstitution(List<PivotEntry> pivotSequence, int size)
   {
       var solution = new double[size];
       
       for (int i = size - 1; i >= 0; i--)
       {
           double sum = _freeTerms[i];
           for (int j = i + 1; j < size; j++)
           {
               sum -= _matrix[i, j] * solution[j];
           }
           solution[i] = sum / _matrix[i, i];
       }
       
       return solution;
   }
   ```

---

### Шаг 2: Обновить координатор (1-2 часа)

1. **Изменить метод SolveSystem:**
   - Убрать использование `DistributedGaussianSolver`
   - Выбрать один воркер из списка
   - Отправить задачу на воркер через HTTP

2. **Добавить выбор воркера:**
   ```csharp
   // Простой выбор: первый доступный воркер
   NodeInfo? selectedWorker = workers.FirstOrDefault();
   
   // Или можно добавить балансировку:
   // - Выбор наименее загруженного воркера
   // - Round-robin
   // - Случайный выбор
   ```

---

### Шаг 3: Добавить endpoint на воркере (30 минут)

1. **Добавить метод в ComputationController:**
   ```csharp
   [HttpPost("solve-distributed")]
   public async Task<IActionResult> SolveDistributed([FromBody] SolveRequest request)
   ```

2. **Реализовать логику:**
   - Создать `LinearSystem` из данных
   - Вызвать `ThreadedGaussianSolver`
   - Вернуть результат

---

### Шаг 4: Тестирование (1-2 часа)

1. **Проверить корректность:**
   - Сравнить результаты с линейным методом
   - Проверить погрешность

2. **Проверить производительность:**
   - Тест на матрице 2000×2000
   - Тест на матрице 5000×5000
   - Тест на матрице 10000×10000

3. **Проверить многопоточность:**
   - Убедиться, что используются все потоки
   - Проверить синхронизацию

---

## Ожидаемые результаты

### До переделки (текущее состояние):
- Матрица 10000×10000: 1018 сек (распределённый) vs 293 сек (линейный)
- Проблема: сетевые задержки

### После переделки (ожидаемое):
- Матрица 10000×10000: ~100-150 сек (распределённый) vs 293 сек (линейный)
- Ускорение: 2-3x быстрее линейного метода
- Причина: нет сетевых задержек, только многопоточность

---

## Преимущества новой архитектуры

1. **Нет сетевых задержек** - все вычисления на одном воркере
2. **Быстрая синхронизация** - между потоками на одном компьютере
3. **Простота реализации** - не нужно координировать несколько воркеров
4. **Лучшая производительность** - многопоточность эффективнее сетевого распределения

---

## Важные моменты

1. **Синхронизация потоков:**
   - Использовать `lock` для критических секций
   - Защитить доступ к общим данным
   - Избежать race conditions

2. **Оптимальное количество потоков:**
   - По умолчанию: `Environment.ProcessorCount`
   - Можно настраивать через параметры

3. **Обратный ход:**
   - Можно тоже распараллелить
   - Но выигрыш будет меньше (меньше работы)

---

## Порядок выполнения

1. ✅ Создать `ThreadedGaussianSolver` (3-4 часа)
2. ✅ Обновить координатор (1-2 часа)
3. ✅ Добавить endpoint на воркере (30 минут)
4. ✅ Протестировать (1-2 часа)
5. ✅ Удалить старый код (1 час)

**Общее время:** 6-10 часов

---

## Готов начать реализацию?

Могу начать с создания `ThreadedGaussianSolver` - это ключевой компонент новой архитектуры.

