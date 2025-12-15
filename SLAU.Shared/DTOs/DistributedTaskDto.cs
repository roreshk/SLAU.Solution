namespace SLAU.Shared.DTOs;

/// <summary>
/// DTO для передачи задачи на удалённый узел
/// </summary>
public class DistributedTaskDto
{
    public int TaskId { get; set; }
    public int StartRow { get; set; }
    public int EndRow { get; set; }
    public double[][] SubMatrix { get; set; } = Array.Empty<double[]>();
    public double[] SubFreeTerms { get; set; } = Array.Empty<double>();
    public int TotalSize { get; set; }
    public int NodeIndex { get; set; }
    public int TotalNodes { get; set; }
    public int[] GlobalRows { get; set; } = Array.Empty<int>();
}

/// <summary>
/// DTO для запроса следующего шага итерации
/// </summary>
public class IterationStepDto
{
    public int Iteration { get; set; }
    public int PivotRowIndex { get; set; }
    public int StartColumn { get; set; }
    public double[] PivotRowData { get; set; } = Array.Empty<double>();
    public double PivotFreeTerm { get; set; }
    public int TotalSize { get; set; }
}

/// <summary>
/// DTO для ответа на шаг итерации
/// </summary>
public class IterationStepResponseDto
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
}

/// <summary>
/// DTO для поиска опорной строки на узле
/// </summary>
public class PivotCandidateRequestDto
{
    public int TaskId { get; set; }
    public int PivotColumn { get; set; }
}

public class PivotCandidateResponseDto
{
    public bool HasCandidate { get; set; }
    public int NodeIndex { get; set; }
    public int GlobalRowIndex { get; set; }
    public double PivotValue { get; set; }
    public int StartColumn { get; set; }
    public double[] RowSegment { get; set; } = Array.Empty<double>();
    public double PivotFreeTerm { get; set; }
}

/// <summary>
/// Комбинированный запрос: поиск pivot + применение итерации
/// </summary>
public class PivotAndIterateRequestDto
{
    public int TaskId { get; set; }
    public int PivotColumn { get; set; }
    public IterationStepDto? IterationStep { get; set; } // Если null - только поиск pivot, если не null - применить итерацию
}

/// <summary>
/// Комбинированный ответ: pivot-кандидат + результат итерации
/// </summary>
public class PivotAndIterateResponseDto
{
    public PivotCandidateResponseDto? PivotCandidate { get; set; }
    public IterationStepResponseDto? IterationResult { get; set; }
}


