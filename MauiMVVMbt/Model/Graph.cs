using System.Collections.ObjectModel;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace MauiMVVMbtDemo.Model;

public class Graph
{
    public ObservableCollection<double> Data = new();

    public LineSeries<double> Series;

    // Create a new graph
    public Graph(string name, SKColor color)
    {
        Series = new LineSeries<double>
        {
            Name = name,
            Values = Data,
            Stroke = new SolidColorPaint(color)
            {
                StrokeThickness = 3
            },
            GeometryFill = null,
            GeometryStroke = null,
            Fill = null
        };
    }

    // Add a reading and remove old readings
    public void AddPoint(double value, int numberOfPoints)
    {
        Data.Add(value);

        while (Data.Count > Math.Max(1, numberOfPoints))
            Data.RemoveAt(0);
    }
}