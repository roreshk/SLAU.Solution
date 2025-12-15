using System;
using System.IO;
using System.Text;
using SLAU.Shared.DTOs;

namespace SLAU.Shared.Utils;

/// <summary>
/// Быстрый бинарный сериализатор больших DTO, чтобы снизить накладные расходы JSON
/// </summary>
public static class BinaryPayloadSerializer
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false);

    public static void WriteDistributedTask(Stream stream, DistributedTaskDto task)
    {
        using var writer = new BinaryWriter(stream, Utf8, leaveOpen: true);
        writer.Write(task.TaskId);
        writer.Write(task.NodeIndex);
        writer.Write(task.StartRow);
        writer.Write(task.EndRow);
        writer.Write(task.TotalSize);
        writer.Write(task.TotalNodes);
        var globalRows = task.GlobalRows ?? Array.Empty<int>();
        writer.Write(globalRows.Length);
        for (int i = 0; i < globalRows.Length; i++)
        {
            writer.Write(globalRows[i]);
        }

        var rows = task.SubMatrix ?? Array.Empty<double[]>();
        writer.Write(rows.Length);
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i] ?? Array.Empty<double>();
            writer.Write(row.Length);
            for (int j = 0; j < row.Length; j++)
            {
                writer.Write(row[j]);
            }
        }

        var freeTerms = task.SubFreeTerms ?? Array.Empty<double>();
        writer.Write(freeTerms.Length);
        for (int i = 0; i < freeTerms.Length; i++)
        {
            writer.Write(freeTerms[i]);
        }
    }

    public static DistributedTaskDto ReadDistributedTask(Stream stream)
    {
        using var reader = new BinaryReader(stream, Utf8, leaveOpen: true);
        var dto = new DistributedTaskDto
        {
            TaskId = reader.ReadInt32(),
            NodeIndex = reader.ReadInt32(),
            StartRow = reader.ReadInt32(),
            EndRow = reader.ReadInt32(),
            TotalSize = reader.ReadInt32(),
            TotalNodes = reader.ReadInt32()
        };

        int globalRowsCount = reader.ReadInt32();
        var globalRows = new int[globalRowsCount];
        for (int i = 0; i < globalRowsCount; i++)
        {
            globalRows[i] = reader.ReadInt32();
        }
        dto.GlobalRows = globalRows;

        int rowCount = reader.ReadInt32();
        var matrix = new double[rowCount][];
        for (int i = 0; i < rowCount; i++)
        {
            int columnCount = reader.ReadInt32();
            var row = new double[columnCount];
            for (int j = 0; j < columnCount; j++)
            {
                row[j] = reader.ReadDouble();
            }
            matrix[i] = row;
        }
        dto.SubMatrix = matrix;

        int ftCount = reader.ReadInt32();
        var freeTerms = new double[ftCount];
        for (int i = 0; i < ftCount; i++)
        {
            freeTerms[i] = reader.ReadDouble();
        }
        dto.SubFreeTerms = freeTerms;

        return dto;
    }

    public static void WriteIterationStep(Stream stream, IterationStepDto step)
    {
        using var writer = new BinaryWriter(stream, Utf8, leaveOpen: true);
        writer.Write(step.Iteration);
        writer.Write(step.PivotRowIndex);
        writer.Write(step.StartColumn);
        writer.Write(step.TotalSize);
        writer.Write(step.PivotFreeTerm);

        var data = step.PivotRowData ?? Array.Empty<double>();
        writer.Write(data.Length);
        for (int i = 0; i < data.Length; i++)
        {
            writer.Write(data[i]);
        }
    }

    public static IterationStepDto ReadIterationStep(Stream stream)
    {
        using var reader = new BinaryReader(stream, Utf8, leaveOpen: true);
        var dto = new IterationStepDto
        {
            Iteration = reader.ReadInt32(),
            PivotRowIndex = reader.ReadInt32(),
            StartColumn = reader.ReadInt32(),
            TotalSize = reader.ReadInt32(),
            PivotFreeTerm = reader.ReadDouble()
        };

        int length = reader.ReadInt32();
        var data = new double[length];
        for (int i = 0; i < length; i++)
        {
            data[i] = reader.ReadDouble();
        }
        dto.PivotRowData = data;

        return dto;
    }

    public static void WritePivotCandidate(Stream stream, PivotCandidateResponseDto dto)
    {
        using var writer = new BinaryWriter(stream, Utf8, leaveOpen: true);
        writer.Write(dto.HasCandidate);
        writer.Write(dto.NodeIndex);
        writer.Write(dto.GlobalRowIndex);
        writer.Write(dto.PivotValue);
        writer.Write(dto.StartColumn);
        writer.Write(dto.PivotFreeTerm);

        var data = dto.RowSegment ?? Array.Empty<double>();
        writer.Write(data.Length);
        for (int i = 0; i < data.Length; i++)
        {
            writer.Write(data[i]);
        }
    }

    public static PivotCandidateResponseDto ReadPivotCandidate(Stream stream)
    {
        using var reader = new BinaryReader(stream, Utf8, leaveOpen: true);
        var dto = new PivotCandidateResponseDto
        {
            HasCandidate = reader.ReadBoolean(),
            NodeIndex = reader.ReadInt32(),
            GlobalRowIndex = reader.ReadInt32(),
            PivotValue = reader.ReadDouble(),
            StartColumn = reader.ReadInt32(),
            PivotFreeTerm = reader.ReadDouble()
        };

        int length = reader.ReadInt32();
        var data = new double[length];
        for (int i = 0; i < length; i++)
        {
            data[i] = reader.ReadDouble();
        }
        dto.RowSegment = data;

        return dto;
    }


    public static void WritePivotAndIterateRequest(Stream stream, PivotAndIterateRequestDto request)
    {
        using var writer = new BinaryWriter(stream, Utf8, leaveOpen: true);
        writer.Write(request.TaskId);
        writer.Write(request.PivotColumn);
        writer.Write(request.IterationStep != null);
        if (request.IterationStep != null)
        {
            WriteIterationStep(stream, request.IterationStep);
        }
    }

    public static PivotAndIterateRequestDto ReadPivotAndIterateRequest(Stream stream)
    {
        using var reader = new BinaryReader(stream, Utf8, leaveOpen: true);
        var dto = new PivotAndIterateRequestDto
        {
            TaskId = reader.ReadInt32(),
            PivotColumn = reader.ReadInt32()
        };
        
        bool hasIteration = reader.ReadBoolean();
        if (hasIteration)
        {
            dto.IterationStep = ReadIterationStep(stream);
        }
        
        return dto;
    }

    public static void WritePivotAndIterateResponse(Stream stream, PivotAndIterateResponseDto response)
    {
        using var writer = new BinaryWriter(stream, Utf8, leaveOpen: true);
        writer.Write(response.PivotCandidate != null);
        if (response.PivotCandidate != null)
        {
            WritePivotCandidate(stream, response.PivotCandidate);
        }
        writer.Write(response.IterationResult != null);
        if (response.IterationResult != null)
        {
            writer.Write(response.IterationResult.Success);
            if (!string.IsNullOrEmpty(response.IterationResult.ErrorMessage))
            {
                var errorBytes = Utf8.GetBytes(response.IterationResult.ErrorMessage);
                writer.Write(errorBytes.Length);
                writer.Write(errorBytes);
            }
            else
            {
                writer.Write(0);
            }
        }
    }

    public static PivotAndIterateResponseDto ReadPivotAndIterateResponse(Stream stream)
    {
        using var reader = new BinaryReader(stream, Utf8, leaveOpen: true);
        var dto = new PivotAndIterateResponseDto();
        
        bool hasPivot = reader.ReadBoolean();
        if (hasPivot)
        {
            dto.PivotCandidate = ReadPivotCandidate(stream);
        }
        
        bool hasIteration = reader.ReadBoolean();
        if (hasIteration)
        {
            dto.IterationResult = new IterationStepResponseDto
            {
                Success = reader.ReadBoolean()
            };
            int errorLength = reader.ReadInt32();
            if (errorLength > 0)
            {
                var errorBytes = reader.ReadBytes(errorLength);
                dto.IterationResult.ErrorMessage = Utf8.GetString(errorBytes);
            }
        }
        
        return dto;
    }

    public static byte[] ToByteArray(Action<Stream> writer)
    {
        using var buffer = new MemoryStream();
        writer(buffer);
        return buffer.ToArray();
    }
}

