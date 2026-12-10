// Adapted from Wayne Mayes' Adding a Live Chart
// to Your Project guide.
// Modified to create a reusable graphing class.

//responsible for creating the graph

using System.Collections.ObjectModel;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace MauiMVVMbtDemo.Model;

public class Graph //
{
    //store graph readings
    public ObservableCollection<double> Data = new(); // 

    //store the line series
    public LineSeries<double> Series; //

    // Create a new graph
    public Graph(string name, SKColor color) //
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
    public void AddPoint(double value, int numberOfPoints) //
    {
        //add new reading
        Data.Add(value);

        //remove old readings if there are too many
        while (Data.Count > Math.Max(1, numberOfPoints))
            Data.RemoveAt(0);
    }
}