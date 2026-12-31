using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinTempCleaner.Core.Discovery;
using WinTempCleaner.Models;
using WinTempCleaner.Services;

namespace WinTempCleaner.Views;

public partial class DiskMapWindow
{
    private void Render()
    {
        DiskMapCanvas.Children.Clear();
        RenderBreadcrumbs();
        var current = CurrentNode;
        DiskMapTrendsPanel.Visibility = _showTrends ? Visibility.Visible : Visibility.Collapsed;
        if (_showTrends)
        {
            RenderTrends();
        }

        if (current == null)
        {
            return;
        }

        double w = DiskMapCanvas.ActualWidth;
        double h = DiskMapCanvas.ActualHeight;
        if (w <= 20 || h <= 20)
        {
            return;
        }

        if (_viewMode == "CITY")
        {
            RenderCity(current, w, h);
            UpdateBudgetLine();
            return;
        }

        if (_viewMode == "SUNBURST")
        {
            RenderSunburst(current, w, h);
            UpdateBudgetLine();
            return;
        }

        if (_viewMode == "CIRCLES")
        {
            RenderCircles(current, w, h);
            UpdateBudgetLine();
            return;
        }

        var layout = TreemapLayoutEngine.CalculateTreeLayout(
            current, 0, 0, w, h,
            maxDepth: 3,
            minSubdivideWidth: 110,
            minSubdivideHeight: 80);

        foreach (var tile in layout.Tiles.Where(t => t.Depth == 1 || (t.Width >= 26 && t.Height >= 18)))
        {
            AddTile(tile);
        }

        UpdateBudgetLine();
    }

    private void RenderSunburst(DiskFolderNode current, double w, double h)
    {
        double centerX = w / 2;
        double centerY = h / 2;
        double scale = Math.Min(w, h) / 2 * 0.98;
        var layout = SunburstLayoutEngine.Calculate(current, maxDepth: 3);

        foreach (var segment in layout.Segments.Where(s => s.Depth == 1 || s.OuterRadius * scale >= 34))
        {
            var node = segment.Node;
            bool isSelected = ReferenceEquals(node, _selected);
            var (background, borderBrush) = TileColors(node);
            var path = new System.Windows.Shapes.Path
            {
                Data = AnnularSectorGeometry(segment, centerX, centerY, scale),
                Fill = new SolidColorBrush(Hex(background)),
                Stroke = isSelected ? (Brush)FindResource("ElectricCyanBrush") : new SolidColorBrush(Hex(borderBrush)),
                StrokeThickness = isSelected ? 2.5 : 1,
                Cursor = Cursors.Hand,
                ToolTip = BuildTooltip(node),
            };
            path.MouseLeftButtonDown += (s, ev) =>
            {
                OnTileClicked(node);
                ev.Handled = true;
            };
            DiskMapCanvas.Children.Add(path);
        }
    }

    private static PathGeometry AnnularSectorGeometry(SunburstSegment segment, double cx, double cy, double scale)
    {
        Point Polar(double radius, double angle)
        {
            return new Point(cx + (radius * scale * Math.Cos(angle)), cy + (radius * scale * Math.Sin(angle)));
        }

        bool largeArc = segment.Sweep > Math.PI;
        var figure = new PathFigure { StartPoint = Polar(segment.OuterRadius, segment.StartAngle), IsClosed = true };
        figure.Segments.Add(new ArcSegment
        {
            Point = Polar(segment.OuterRadius, segment.EndAngle),
            Size = new Size(segment.OuterRadius * scale, segment.OuterRadius * scale),
            SweepDirection = SweepDirection.Clockwise,
            IsLargeArc = largeArc,
        });

        if (segment.InnerRadius > 0.001)
        {
            figure.Segments.Add(new LineSegment { Point = Polar(segment.InnerRadius, segment.EndAngle) });
            figure.Segments.Add(new ArcSegment
            {
                Point = Polar(segment.InnerRadius, segment.StartAngle),
                Size = new Size(segment.InnerRadius * scale, segment.InnerRadius * scale),
                SweepDirection = SweepDirection.Counterclockwise,
                IsLargeArc = largeArc,
            });
        }
        else
        {
            figure.Segments.Add(new LineSegment { Point = new Point(cx, cy) });
        }

        var pathGeometry = new PathGeometry();
        pathGeometry.Figures.Add(figure);
        pathGeometry.Freeze();
        return pathGeometry;
    }

    private void RenderCircles(DiskFolderNode current, double w, double h)
    {
        double centerX = w / 2;
        double centerY = h / 2;
        double scale = Math.Min(w, h) / 2 * 0.98;
        var layout = CirclePackLayoutEngine.Calculate(current, maxDepth: 3);

        foreach (var tile in layout.Tiles.Where(t => t.Depth == 1 || t.Radius * scale >= 14))
        {
            var node = tile.Node;
            bool isSelected = ReferenceEquals(node, _selected);
            var (background, borderBrush) = TileColors(node);
            double radiusPx = tile.Radius * scale;
            var ellipse = new System.Windows.Shapes.Ellipse
            {
                Width = radiusPx * 2,
                Height = radiusPx * 2,
                Fill = new SolidColorBrush(Hex(background)),
                Stroke = isSelected ? (Brush)FindResource("ElectricCyanBrush") : new SolidColorBrush(Hex(borderBrush)),
                StrokeThickness = isSelected ? 2.5 : 1,
                Cursor = Cursors.Hand,
                ToolTip = BuildTooltip(node),
            };
            ellipse.MouseLeftButtonDown += (s, ev) =>
            {
                OnTileClicked(node);
                ev.Handled = true;
            };
            Canvas.SetLeft(ellipse, centerX + ((tile.CenterX * scale) - radiusPx));
            Canvas.SetTop(ellipse, centerY + ((tile.CenterY * scale) - radiusPx));
            DiskMapCanvas.Children.Add(ellipse);

            if (radiusPx * 2 >= 58)
            {
                var label = new TextBlock
                {
                    Text = node.IsFoldedOther ? $"{node.Name} ({node.FoldedItemCount})" : node.Name,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Hex("#F8FAFC")),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = (radiusPx * 2) - 10,
                    IsHitTestVisible = false,
                };
                Canvas.SetLeft(label, centerX + (tile.CenterX * scale) - ((radiusPx * 2 - 10) / 2));
                Canvas.SetTop(label, centerY + (tile.CenterY * scale) - 7);
                DiskMapCanvas.Children.Add(label);
            }
        }
    }

    private void RenderCity(DiskFolderNode current, double w, double h)
    {
        var layout = TreemapLayoutEngine.CalculateTreeLayout(current, 0, 0, 100, 100, maxDepth: 1);
        double maxHeight = Math.Min(h * 0.34, 220);
        var boxes = DiskCityGeometry.BuildBoxes(layout.Tiles, DateTime.UtcNow, maxHeight);

        double groundScaleX = (w * 0.86) / 200;
        double groundScaleY = groundScaleX * 0.5;
        double originX = w / 2;
        double originY = maxHeight + (h * 0.06);

        Point Project(double fx, double fy, double heightPx)
        {
            return new Point(
                originX + ((fx - fy) * groundScaleX),
                originY + ((fx + fy) * groundScaleY) - heightPx);
        }

        foreach (var box in boxes)
        {
            double x0 = box.FootprintX, y0 = box.FootprintY;
            double x1 = x0 + box.FootprintWidth, y1 = y0 + box.FootprintHeight;
            double bh = Math.Max(2, box.HeightPx);

            var a = Project(x0, y0, 0);
            var b = Project(x1, y0, 0);
            var c = Project(x1, y1, 0);
            var d = Project(x0, y1, 0);
            var aT = Project(x0, y0, bh);
            var bT = Project(x1, y0, bh);
            var cT = Project(x1, y1, bh);
            var dT = Project(x0, y1, bh);

            var (background, borderBrush) = TileColors(box.Node);
            bool isSelected = ReferenceEquals(box.Node, _selected);
            Brush stroke = isSelected ? (Brush)FindResource("ElectricCyanBrush") : new SolidColorBrush(Hex(borderBrush));
            double strokeWidth = isSelected ? 2.5 : 1;

            void AddFace(Point[] points, double shadeFactor)
            {
                var polygon = new System.Windows.Shapes.Polygon
                {
                    Points = new PointCollection(points),
                    Fill = new SolidColorBrush(Shade(Hex(background), shadeFactor)),
                    Stroke = stroke,
                    StrokeThickness = strokeWidth,
                    Cursor = Cursors.Hand,
                    ToolTip = BuildTooltip(box.Node),
                };
                polygon.MouseLeftButtonDown += (s, ev) =>
                {
                    OnTileClicked(box.Node);
                    ev.Handled = true;
                };
                DiskMapCanvas.Children.Add(polygon);
            }

            AddFace(new[] { d, c, cT, dT }, 0.55);
            AddFace(new[] { b, c, cT, bT }, 0.75);
            AddFace(new[] { aT, bT, cT, dT }, 1.18);

            if (box.FootprintWidth * groundScaleX > 64 && box.HeightPx > 4)
            {
                var center = Project(x0 + (box.FootprintWidth / 2), y0 + (box.FootprintHeight / 2), bh);
                var label = new TextBlock
                {
                    Text = box.Node.Name,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Hex("#F8FAFC")),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = Math.Max(20, box.FootprintWidth * groundScaleX),
                    IsHitTestVisible = false,
                };
                Canvas.SetLeft(label, center.X - 30);
                Canvas.SetTop(label, center.Y - 14);
                DiskMapCanvas.Children.Add(label);
            }
        }
    }

    private static Color Shade(Color color, double factor)
    {
        byte Scale(byte component)
        {
            return (byte)Math.Clamp(component * factor, 0, 255);
        }

        return Color.FromRgb(Scale(color.R), Scale(color.G), Scale(color.B));
    }

    private void AddTile(TreeTile tile)
    {
        var node = tile.Node;
        double tileX = Math.Max(0, tile.X + 1.5);
        double tileY = Math.Max(0, tile.Y + 1.5);
        double tileW = Math.Max(2, tile.Width - 3);
        double tileH = Math.Max(2, tile.Height - 3);
        bool isSelected = ReferenceEquals(node, _selected);

        var (background, borderBrush) = TileColors(node);
        var border = new Border
        {
            Width = tileW,
            Height = tileH,
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(isSelected ? 2.5 : 1),
            Background = new SolidColorBrush(Hex(background)),
            BorderBrush = isSelected ? (Brush)FindResource("ElectricCyanBrush") : new SolidColorBrush(Hex(borderBrush)),
            Cursor = Cursors.Hand,
            ClipToBounds = true,
            ToolTip = BuildTooltip(node),
        };

        if (tileW > 58 && tileH > 30)
        {
            var panel = new StackPanel
            {
                Margin = new Thickness(5, 4, 5, 4),
                VerticalAlignment = VerticalAlignment.Center,
            };
            panel.Children.Add(new TextBlock
            {
                Text = node.IsFoldedOther ? $"{node.Name} ({node.FoldedItemCount})" : node.Name,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Hex("#F8FAFC")),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = Math.Max(10, tileW - 10),
            });
            if (tileH > 54)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = TargetFolderInfo.FormatBytes(node.SizeBytes),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Hex("#94A3B8")),
                    Margin = new Thickness(0, 1, 0, 0),
                });
            }

            border.Child = panel;
        }

        border.MouseLeftButtonDown += (s, ev) =>
        {
            OnTileClicked(node);
            ev.Handled = true;
        };

        Canvas.SetLeft(border, tileX);
        Canvas.SetTop(border, tileY);
        DiskMapCanvas.Children.Add(border);
    }

    private string BuildTooltip(DiskFolderNode node)
    {
        string extra = node.IsFoldedOther
            ? $"\n{node.FoldedItemCount} {LocalizationService.Get("DiskMapFiles")}"
            : string.Empty;

        if (!node.IsFile && !node.IsFoldedOther && _snapshot != null && node.SizeBytes >= 1024L * 1024 * 1024)
        {
            var entries = (_filteredEntries ?? _snapshot.Entries).Where(e =>
                node.RelativePath.Length == 0 ||
                e.RelativePath.StartsWith(node.RelativePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            var scale = HumanScaleService.Describe(entries);
            if (scale != null)
            {
                string kindLabel = LocalizationService.Get(scale.Kind switch
                {
                    MediaKind.Photo => "DiskMapHumanPhotos",
                    MediaKind.Video => "DiskMapHumanVideos",
                    _ => "DiskMapHumanAudio",
                });
                extra += "\n" + string.Format(
                    CultureInfo.CurrentCulture,
                    LocalizationService.Get("DiskMapHuman"),
                    scale.Count,
                    kindLabel,
                    TargetFolderInfo.FormatBytes(scale.AverageBytes));
            }
        }

        return $"{node.Name}\n{LocalizationService.Get("DiskMapSize")}: {TargetFolderInfo.FormatBytes(node.SizeBytes)}{extra}\n{node.FullPath}";
    }

    private void OnTileClicked(DiskFolderNode node)
    {
        if (node.IsFile)
        {
            _selected = node;
            DiskMapRecycleBtn.IsEnabled = true;
            DiskMapOffloadBtn.IsEnabled = true;
            DiskMapMoveCredentialBtn.IsEnabled = _snapshot != null &&
                MisplacedCredentialService.FindMisplaced(_snapshot).Any(f =>
                    string.Equals(f.RelativePath, node.RelativePath, StringComparison.OrdinalIgnoreCase));
            var current = CurrentNode;
            double percent = current != null && current.SizeBytes > 0
                ? node.SizeBytes * 100d / current.SizeBytes
                : 0d;
            DiskMapDetailsText.Text =
                $"{node.Name} — {LocalizationService.Get("DiskMapSize")}: {TargetFolderInfo.FormatBytes(node.SizeBytes)} ({percent.ToString("0.0", CultureInfo.CurrentCulture)}%)\n" +
                $"{LocalizationService.Get("DiskMapModified")}: {node.LastWriteUtc.ToLocalTime():yyyy-MM-dd HH:mm}\n{node.FullPath}";

            if (_snapshot != null)
            {
                var sizes = _snapshot.Entries.Select(e => e.SizeBytes).ToList();
                var inputs = ReclaimScoreService.CreateInputsForFile(
                    node.FullPath,
                    ReclaimScoreService.ComputeSizePercentile(sizes, node.SizeBytes),
                    node.LastAccessUtc == default ? null : node.LastAccessUtc,
                    lastUsedEstimated: node.LastAccessUtc == node.LastWriteUtc,
                    regenerable: null,
                    duplicateExists: null);
                var scored = ReclaimScoreService.Evaluate(inputs);
                DiskMapDetailsText.Text +=
                    $"\n{LocalizationService.Get("DiskMapReclaim")}: {(scored.Score.HasValue ? $"{scored.Score}/100 · {scored.Confidence}" : "—")}" +
                    (scored.MissingSignals.Count > 0 ? $" ({string.Join(", ", scored.MissingSignals)})" : string.Empty);
            }

            Render();
            return;
        }

        if (node.IsFoldedOther)
        {
            _selected = node;
            DiskMapRecycleBtn.IsEnabled = false;
            DiskMapOffloadBtn.IsEnabled = false;
            DiskMapMoveCredentialBtn.IsEnabled = false;
            DiskMapDetailsText.Text =
                $"{node.Name} — {node.FoldedItemCount} {LocalizationService.Get("DiskMapFiles")} · {TargetFolderInfo.FormatBytes(node.SizeBytes)}";
            Render();
            return;
        }

        _nav.Add(node);
        _selected = null;
        DiskMapRecycleBtn.IsEnabled = false;
        DiskMapOffloadBtn.IsEnabled = false;
        DiskMapMoveCredentialBtn.IsEnabled = false;
        DiskMapDetailsText.Text = string.Empty;
        Render();
    }

    private void RenderBreadcrumbs()
    {
        DiskMapBreadcrumbPanel.Children.Clear();
        for (int i = 0; i < _nav.Count; i++)
        {
            int index = i;
            if (i > 0)
            {
                DiskMapBreadcrumbPanel.Children.Add(new TextBlock
                {
                    Text = "›",
                    Margin = new Thickness(4, 2, 4, 0),
                    Foreground = (Brush)FindResource("TextMutedBrush"),
                });
            }

            var button = new Button
            {
                Content = _nav[i].Name,
                Style = (Style)FindResource("PillButton"),
                Padding = new Thickness(9, 3, 9, 3),
                FontSize = 12,
            };
            button.Click += (s, ev) =>
            {
                _nav.RemoveRange(index + 1, _nav.Count - index - 1);
                _selected = null;
                DiskMapRecycleBtn.IsEnabled = false;
                DiskMapOffloadBtn.IsEnabled = false;
                DiskMapMoveCredentialBtn.IsEnabled = false;
                DiskMapDetailsText.Text = string.Empty;
                Render();
            };
            DiskMapBreadcrumbPanel.Children.Add(button);
        }
    }

    private static Color Hex(string hex)
    {
        return (Color)ColorConverter.ConvertFromString(hex);
    }

    private static (string Background, string Border) TileColors(DiskFolderNode node)
    {
        if (node.IsFoldedOther)
        {
            return ("#171310", "#8A6D3B");
        }

        if (!node.IsFile)
        {
            return ("#0D1B26", "#2E7D8C");
        }

        return Path.GetExtension(node.Name).ToLowerInvariant() switch
        {
            ".mp4" or ".mkv" or ".avi" or ".mov" or ".wmv" or ".webm" => ("#21152E", "#8B5CF6"),
            ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".webp" or ".heic" => ("#2A2111", "#D9A441"),
            ".mp3" or ".wav" or ".flac" or ".aac" or ".ogg" => ("#2E1522", "#DB2777"),
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".iso" => ("#2A1E11", "#EA8C3C"),
            ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt" => ("#12233D", "#4F83CC"),
            ".exe" or ".msi" or ".dll" or ".sys" => ("#2A1114", "#D64550"),
            ".cs" or ".ts" or ".js" or ".py" or ".json" or ".cpp" or ".h" => ("#12291C", "#3FA46A"),
            _ => ("#151A21", "#54677D"),
        };
    }
}
