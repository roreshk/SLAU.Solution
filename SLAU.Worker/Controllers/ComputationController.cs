using Microsoft.AspNetCore.Mvc;
using SLAU.Shared.DTOs;
using SLAU.Shared.Models;
using SLAU.Shared.Services;
using SLAU.Shared.Utils;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace SLAU.Worker.Controllers;

/// <summary>
/// Контроллер для выполнения вычислений на воркере
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class ComputationController : ControllerBase
{
    private static readonly Dictionary<int, ComputationState> _activeComputations = new();
    private static readonly object _lockObject = new();
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Инициализация задачи распределённого вычисления
    /// </summary>
    [HttpPost("initialize")]
    public async Task<IActionResult> InitializeTask()
    {
        try
        {
            var task = await DeserializeDistributedTaskAsync();
            lock (_lockObject)
            {
                var globalRowIndices = BuildGlobalRowIndices(task);

                var state = new ComputationState
                {
                    TaskId = task.TaskId,
                    NodeIndex = task.NodeIndex,
                    StartRow = task.StartRow,
                    EndRow = task.EndRow,
                    TotalSize = task.TotalSize,
                    TotalNodes = task.TotalNodes,
                    Matrix = Matrix.FromJaggedArray(task.SubMatrix),
                    FreeTerms = task.SubFreeTerms,
                    GlobalRowIndices = globalRowIndices,
                    ProcessedFlags = new bool[task.TotalSize]
                };

                _activeComputations[task.TaskId] = state;
            }

            return Ok(new { success = true, message = "Задача инициализирована" });
        }
        catch (Exception ex)
        {
            return BadRequest(new { success = false, error = ex.Message });
        }
    }

    /// <summary>
    /// Получение кандидата на опорную строку от узла
    /// </summary>
    [HttpPost("pivot-info")]
    public IActionResult GetPivotCandidate([FromBody] PivotCandidateRequestDto request, [FromQuery] int? taskId = null)
    {
        try
        {
            ComputationState? state;
            lock (_lockObject)
            {
                var key = taskId ?? request.TaskId;
                if (!_activeComputations.TryGetValue(key, out state))
                {
                    return NotFound(new { success = false, error = "Задача не найдена" });
                }
            }

            double maxAbs = 0;
            double bestValue = 0;
            int bestRow = -1;
            double[]? bestRowSegment = null;
            double bestFreeTerm = 0;
            int startColumn = Math.Clamp(request.PivotColumn, 0, state.TotalSize - 1);

            double[] BuildRowSegment(int localRowIndex)
            {
                var row = state.Matrix.GetRow(localRowIndex);
                int length = state.TotalSize - startColumn;
                if (length <= 0)
                {
                    length = 1;
                }

                var segment = new double[length];
                Array.Copy(row, startColumn, segment, 0, length);
                return segment;
            }

            for (int localRowIndex = 0; localRowIndex < state.GlobalRowIndices.Count; localRowIndex++)
            {
                int globalRowIndex = state.GlobalRowIndices[localRowIndex];
                if (state.ProcessedFlags[globalRowIndex])
                    continue;

                double value = state.Matrix[localRowIndex, startColumn];
                double absValue = Math.Abs(value);
                if (absValue > maxAbs)
                {
                    maxAbs = absValue;
                    bestValue = value;
                    bestRow = globalRowIndex;
                    bestRowSegment = BuildRowSegment(localRowIndex);
                    bestFreeTerm = state.FreeTerms[localRowIndex];
                }
            }

            var dto = new PivotCandidateResponseDto
            {
                HasCandidate = bestRow >= 0,
                NodeIndex = state.NodeIndex,
                GlobalRowIndex = bestRow,
                PivotValue = bestValue,
                StartColumn = startColumn,
                RowSegment = bestRowSegment ?? Array.Empty<double>(),
                PivotFreeTerm = bestFreeTerm
            };

            var payload = BinaryPayloadSerializer.ToByteArray(stream =>
                BinaryPayloadSerializer.WritePivotCandidate(stream, dto));
            return File(payload, "application/octet-stream");
        }
        catch (Exception ex)
        {
            return BadRequest(new { success = false, error = ex.Message });
        }
    }

    /// <summary>
    /// Выполнение шага итерации метода Гаусса
    /// </summary>
    [HttpPost("iteration")]
    public async Task<IActionResult> ProcessIteration([FromQuery] int? taskId = null)
    {
        try
        {
            var step = await DeserializeIterationStepAsync();
            ComputationState? state;
            lock (_lockObject)
            {
                // Ищем задачу по taskId из query или берём первую активную
                if (taskId.HasValue)
                {
                    _activeComputations.TryGetValue(taskId.Value, out state);
                }
                else
                {
                    state = _activeComputations.Values.FirstOrDefault();
                }
                
                if (state == null)
                {
                    return BadRequest(new IterationStepResponseDto
                    {
                        Success = false,
                        ErrorMessage = "Задача не найдена"
                    });
                }
            }

            var response = ProcessGaussianStep(state, step);
            return Ok(response);
        }
        catch (Exception ex)
        {
            return Ok(new IterationStepResponseDto
            {
                Success = false,
                ErrorMessage = ex.Message
            });
        }
    }


    /// <summary>
    /// Комбинированный endpoint: поиск pivot + применение итерации (оптимизация для уменьшения HTTP запросов)
    /// </summary>
    [HttpPost("pivot-and-iterate")]
    public async Task<IActionResult> PivotAndIterate([FromQuery] int? taskId = null)
    {
        try
        {
            var request = await DeserializePivotAndIterateRequestAsync();
            ComputationState? state;
            lock (_lockObject)
            {
                var key = taskId ?? request.TaskId;
                if (!_activeComputations.TryGetValue(key, out state))
                {
                    return NotFound(new { success = false, error = "Задача не найдена" });
                }
            }

            // 1. Ищем pivot-кандидата
            PivotCandidateResponseDto? pivotCandidate = null;
            double maxAbs = 0;
            double bestValue = 0;
            int bestRow = -1;
            double[]? bestRowSegment = null;
            double bestFreeTerm = 0;
            int startColumn = Math.Clamp(request.PivotColumn, 0, state.TotalSize - 1);

            double[] BuildRowSegment(int localRowIndex)
            {
                var row = state.Matrix.GetRow(localRowIndex);
                int length = state.TotalSize - startColumn;
                if (length <= 0) length = 1;
                var segment = new double[length];
                Array.Copy(row, startColumn, segment, 0, length);
                return segment;
            }

            for (int localRowIndex = 0; localRowIndex < state.GlobalRowIndices.Count; localRowIndex++)
            {
                int globalRowIndex = state.GlobalRowIndices[localRowIndex];
                if (state.ProcessedFlags[globalRowIndex])
                    continue;

                double value = state.Matrix[localRowIndex, startColumn];
                double absValue = Math.Abs(value);
                if (absValue > maxAbs)
                {
                    maxAbs = absValue;
                    bestValue = value;
                    bestRow = globalRowIndex;
                    bestRowSegment = BuildRowSegment(localRowIndex);
                    bestFreeTerm = state.FreeTerms[localRowIndex];
                }
            }

            if (bestRow >= 0)
            {
                pivotCandidate = new PivotCandidateResponseDto
                {
                    HasCandidate = true,
                    NodeIndex = state.NodeIndex,
                    GlobalRowIndex = bestRow,
                    PivotValue = bestValue,
                    StartColumn = startColumn,
                    RowSegment = bestRowSegment ?? Array.Empty<double>(),
                    PivotFreeTerm = bestFreeTerm
                };
            }
            else
            {
                pivotCandidate = new PivotCandidateResponseDto
                {
                    HasCandidate = false,
                    NodeIndex = state.NodeIndex,
                    GlobalRowIndex = -1,
                    PivotValue = 0,
                    StartColumn = startColumn,
                    RowSegment = Array.Empty<double>(),
                    PivotFreeTerm = 0
                };
            }

            // 2. Если есть данные для итерации, применяем их
            IterationStepResponseDto? iterationResult = null;
            if (request.IterationStep != null)
            {
                iterationResult = ProcessGaussianStep(state, request.IterationStep);
            }

            var response = new PivotAndIterateResponseDto
            {
                PivotCandidate = pivotCandidate,
                IterationResult = iterationResult
            };

            var payload = BinaryPayloadSerializer.ToByteArray(stream =>
                BinaryPayloadSerializer.WritePivotAndIterateResponse(stream, response));
            return File(payload, "application/octet-stream");
        }
        catch (Exception ex)
        {
            return BadRequest(new { success = false, error = ex.Message });
        }
    }

    /// <summary>
    /// Очистка задачи
    /// </summary>
    [HttpDelete("task/{taskId}")]
    public IActionResult ClearTask(int taskId)
    {
        lock (_lockObject)
        {
            _activeComputations.Remove(taskId);
        }
        return Ok(new { success = true });
    }

    /// <summary>
    /// Решение СЛАУ линейным (однопоточным) методом Гаусса
    /// </summary>
    [HttpPost("solve-linear")]
    public IActionResult SolveLinear([FromBody] SolveRequest request)
    {
        try
        {
            if (request.Matrix == null || request.Matrix.Length == 0)
                return BadRequest(new { error = "Матрица не может быть пустой" });
            if (request.FreeTerms == null || request.FreeTerms.Length == 0)
                return BadRequest(new { error = "Столбец свободных членов не может быть пустым" });
            if (request.Matrix.Length != request.FreeTerms.Length)
                return BadRequest(new { error = "Число строк матрицы должно совпадать с числом свободных членов" });

            var firstRow = request.Matrix[0];
            if (firstRow == null || firstRow.Length == 0)
                return BadRequest(new { error = "Строки матрицы не могут быть пустыми" });

            if (request.Matrix.Any(row => row == null || row.Length != firstRow.Length))
                return BadRequest(new { error = "Все строки матрицы должны иметь одинаковую длину" });

            if (firstRow.Length != request.Matrix.Length)
                return BadRequest(new { error = "Матрица должна быть квадратной" });

            var system = new LinearSystem(
                Matrix.FromJaggedArray(request.Matrix),
                request.FreeTerms
            );

            // Используем однопоточный метод Гаусса
            var (solution, elapsedMs) = GaussianElimination.Solve(system);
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

    /// <summary>
    /// Решение СЛАУ распределённым (многопоточным) методом Гаусса
    /// </summary>
    [HttpPost("solve-distributed")]
    public IActionResult SolveDistributed([FromBody] SolveRequest request)
    {
        try
        {
            if (request.Matrix == null || request.Matrix.Length == 0)
                return BadRequest(new { error = "Матрица не может быть пустой" });
            if (request.FreeTerms == null || request.FreeTerms.Length == 0)
                return BadRequest(new { error = "Столбец свободных членов не может быть пустым" });
            if (request.Matrix.Length != request.FreeTerms.Length)
                return BadRequest(new { error = "Число строк матрицы должно совпадать с числом свободных членов" });

            var firstRow = request.Matrix[0];
            if (firstRow == null || firstRow.Length == 0)
                return BadRequest(new { error = "Строки матрицы не могут быть пустыми" });

            if (request.Matrix.Any(row => row == null || row.Length != firstRow.Length))
                return BadRequest(new { error = "Все строки матрицы должны иметь одинаковую длину" });

            if (firstRow.Length != request.Matrix.Length)
                return BadRequest(new { error = "Матрица должна быть квадратной" });

            var system = new LinearSystem(
                Matrix.FromJaggedArray(request.Matrix),
                request.FreeTerms
            );

            // Используем многопоточный метод Гаусса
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

    /// <summary>
    /// Проверка работоспособности воркера
    /// </summary>
    [HttpGet("health")]
    [HttpHead("health")]
    public IActionResult Health()
    {
        return Ok(new { status = "healthy", type = "worker", timestamp = DateTime.UtcNow });
    }

    private IterationStepResponseDto ProcessGaussianStep(ComputationState state, IterationStepDto step)
    {
        double pivotValue = step.PivotRowData.Length > 0 ? step.PivotRowData[0] : 0.0;
        if (Math.Abs(pivotValue) < 1e-12)
        {
            return new IterationStepResponseDto
            {
                Success = false,
                ErrorMessage = "Опорный элемент близок к нулю"
            };
        }

        var globalRows = state.GlobalRowIndices;
        var matrix = state.Matrix;
        var freeTerms = state.FreeTerms;
        var processedFlags = state.ProcessedFlags;
        int totalSize = state.TotalSize;
        int startColumn = step.StartColumn;
        var pivotRowData = step.PivotRowData;

        void ProcessRow(int localRowIndex)
        {
            int globalRowIndex = globalRows[localRowIndex];
            if (processedFlags[globalRowIndex] || globalRowIndex == step.PivotRowIndex)
                return;

            double leadingValue = matrix[localRowIndex, startColumn];
            double factor = leadingValue / pivotValue;
            if (Math.Abs(factor) < 1e-16)
                return;

            for (int j = 0; j < pivotRowData.Length; j++)
            {
                int columnIndex = startColumn + j;
                if (columnIndex >= totalSize)
                    break;
                matrix[localRowIndex, columnIndex] -= factor * pivotRowData[j];
            }

            freeTerms[localRowIndex] -= factor * step.PivotFreeTerm;
        }

        int rowCount = globalRows.Count;
        if (rowCount >= 32)
        {
            var partitions = Partitioner.Create(0, rowCount);
            Parallel.ForEach(partitions, range =>
            {
                for (int localRowIndex = range.Item1; localRowIndex < range.Item2; localRowIndex++)
                {
                    ProcessRow(localRowIndex);
                }
            });
        }
        else
        {
            for (int localRowIndex = 0; localRowIndex < rowCount; localRowIndex++)
            {
                ProcessRow(localRowIndex);
            }
        }

        processedFlags[step.PivotRowIndex] = true;

        return new IterationStepResponseDto { Success = true };
    }

    private bool IsBinaryRequest()
    {
        var contentType = Request.ContentType;
        return contentType != null &&
               contentType.StartsWith("application/octet-stream", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<DistributedTaskDto> DeserializeDistributedTaskAsync()
    {
        if (IsBinaryRequest())
        {
            var buffer = await ReadBodyAsBytesAsync();
            using var stream = new MemoryStream(buffer, writable: false);
            return BinaryPayloadSerializer.ReadDistributedTask(stream);
        }

        var dto = await JsonSerializer.DeserializeAsync<DistributedTaskDto>(
            Request.Body, _jsonOptions, HttpContext.RequestAborted);
        return dto ?? throw new InvalidOperationException("Не удалось десериализовать задачу");
    }

    private async Task<IterationStepDto> DeserializeIterationStepAsync()
    {
        if (IsBinaryRequest())
        {
            var buffer = await ReadBodyAsBytesAsync();
            using var stream = new MemoryStream(buffer, writable: false);
            return BinaryPayloadSerializer.ReadIterationStep(stream);
        }

        var dto = await JsonSerializer.DeserializeAsync<IterationStepDto>(
            Request.Body, _jsonOptions, HttpContext.RequestAborted);
        return dto ?? throw new InvalidOperationException("Не удалось десериализовать шаг итерации");
    }

    private async Task<PivotAndIterateRequestDto> DeserializePivotAndIterateRequestAsync()
    {
        if (IsBinaryRequest())
        {
            var buffer = await ReadBodyAsBytesAsync();
            using var stream = new MemoryStream(buffer, writable: false);
            return BinaryPayloadSerializer.ReadPivotAndIterateRequest(stream);
        }

        var dto = await JsonSerializer.DeserializeAsync<PivotAndIterateRequestDto>(
            Request.Body, _jsonOptions, HttpContext.RequestAborted);
        return dto ?? throw new InvalidOperationException("Не удалось десериализовать комбинированный запрос");
    }

    private async Task<byte[]> ReadBodyAsBytesAsync()
    {
        using var ms = new MemoryStream();
        await Request.Body.CopyToAsync(ms, HttpContext.RequestAborted);
        return ms.ToArray();
    }

    private static List<int> BuildGlobalRowIndices(DistributedTaskDto task)
    {
        if (task.GlobalRows is { Length: > 0 })
        {
            return task.GlobalRows.ToList();
        }

        int expectedRows = task.SubMatrix.Length;
        var indices = new List<int>(expectedRows);

        // Обратная совместимость: если координатор прислал только диапазон строк
        if (task.EndRow >= task.StartRow)
        {
            int blockLength = Math.Min(expectedRows, task.EndRow - task.StartRow + 1);
            for (int i = 0; i < blockLength; i++)
            {
                indices.Add(task.StartRow + i);
            }
        }

        // Фолбэк на классическое циклическое распределение
        if (indices.Count < expectedRows)
        {
            for (int row = task.NodeIndex; indices.Count < expectedRows && row < task.TotalSize; row += task.TotalNodes)
            {
                indices.Add(row);
            }
        }

        return indices;
    }

    private class ComputationState
    {
        public int TaskId { get; set; }
        public int NodeIndex { get; set; }
        public int StartRow { get; set; }
        public int EndRow { get; set; }
        public int TotalSize { get; set; }
        public int TotalNodes { get; set; }
        public Matrix Matrix { get; set; } = null!;
        public double[] FreeTerms { get; set; } = Array.Empty<double>();
        public List<int> GlobalRowIndices { get; set; } = new(); // Глобальные индексы строк, принадлежащих узлу
        public bool[] ProcessedFlags { get; set; } = Array.Empty<bool>();
    }

    public class SolveRequest
    {
        public double[][] Matrix { get; set; } = Array.Empty<double[]>();
        public double[] FreeTerms { get; set; } = Array.Empty<double>();
    }
}

