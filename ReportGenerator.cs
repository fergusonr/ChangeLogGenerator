using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;

#if WINDOWS
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
#endif

using LibGit2Sharp;


namespace ChangeLogGenerator
{
	public class ReportGenerator
	{
		public enum OutputType { Txt, Rtf, Html,
#if WINDOWS
			Pdf, 
#endif
			Md };

		public bool NoCredit { get; set; }

		internal class ChangeLog
		{
			internal string Name; // branch name
			internal Dictionary<Tag, List<string>> Commits = [];
		}

		internal struct Tag
		{
			internal List<string> Names = [];
			internal DateTime Date;

			public Tag(){}

			public override readonly string ToString() => $"{Names.FirstOrDefault()} {Date:D}";

			public override readonly int GetHashCode() => Names.FirstOrDefault().GetHashCode();
		}

		private readonly Repository _repo;
		private readonly Branch _branch;

		private readonly ChangeLog _changeLog = new();
		private const string _untagged = "Untagged";

		/// <summary>
		/// Git log generator
		/// </summary>
		public ReportGenerator(string repoPath, string namedBranch)
		{
			_repo = new Repository(repoPath);

			if (namedBranch == null)
				_branch = _repo.Branches.FirstOrDefault(x => x.IsCurrentRepositoryHead); // master/main
			else
				_branch = _repo.Branches.FirstOrDefault(x => x.FriendlyName == namedBranch);

			if (_branch == null)
				throw new Exception($"Branch {namedBranch} not found");

			_changeLog.Name = _branch.FriendlyName;

			Console.Error.WriteLine($"{_branch.FriendlyName} commits {_branch.Commits.Count():#,##0} tags {_repo.Tags.Count():#,##0}");

			var timer = new Stopwatch();
			timer.Start();

			var currentTag = new Tag();


			// cache tags
			var tags = new Dictionary<string, List<string>>();

			foreach (var tag in _repo.Tags)
			{
				if (!tags.ContainsKey(tag.Reference.TargetIdentifier))
					tags[tag.Reference.TargetIdentifier] = [];

				tags[tag.Reference.TargetIdentifier].Add(tag.FriendlyName);
			}

			// gather and collate all git data
			foreach (var commit in _branch.Commits.OrderByDescending(x => x.Author.When))
			{
				if (tags.TryGetValue(commit.Sha, out List<string> value))
				{
					currentTag.Names = value;
					currentTag.Date = commit.Author.When.Date;
				}

				if (currentTag.Date == DateTime.MinValue)
				{
					currentTag.Names.Add(_untagged);
					currentTag.Date = commit.Author.When.Date;
				}

				if (!_changeLog.Commits.ContainsKey(currentTag))
					_changeLog.Commits[currentTag] = [];

				_changeLog.Commits[currentTag].Add(commit.Message.TrimEnd('\r', '\n'));
			}

			timer.Stop();

			Console.Error.WriteLine($"Duration {timer.Elapsed.Hours:00}:{timer.Elapsed.Minutes:00}:{timer.Elapsed.Seconds:00}");

			_repo.Dispose();
		}

		/// <summary>
		/// Generate log report
		/// </summary>
		public void Generate(OutputType outputType, TextWriter outStream, string outFile)
		{
			const string text = "Generated with";
			string gitUrl = $"https://github.com/fergusonr/{typeof(ReportGenerator).Namespace}";

			// tag version banner
			var bCol = Color.DarkGreen;
			var bColU = Color.Orange;
			var fCol = Color.White;

			#region Html
			///
			/// Html
			///
			if (outputType == OutputType.Html)
			{
				outStream.WriteLine(@"
<html>
<head>
<style>
body {font-family: ""Arial""}
label1 {background-color:DarkGreen;color:white;}
label2 {background-color:Orange;color:white;}
</style>
</head>    
<body>
");

				foreach (var tag in _changeLog.Commits.OrderByDescending(x => x.Key.Date))
				{
					var col = tag.Key.Names.First() == _untagged ? 2 : 1;

					foreach (var name in tag.Key.Names)
						outStream.WriteLine($"<label{col}>&nbsp;{name}&nbsp;</label{col}>");

					outStream.WriteLine($"<table>\n<tr><td><b>{tag.Key.Date:D}</b></td></tr>");

					foreach (var message in tag.Value)
					{
						var messageMod = message.Replace("\"", "&quot;"); // order is important
						messageMod = messageMod.Replace("'", "&apos;");
						messageMod = messageMod.Replace("<", "&lt;");
						messageMod = messageMod.Replace(">", "&gt;");
						messageMod = messageMod.Replace("\n", "<br>\n&ensp;&ensp;");

						outStream.WriteLine($"<tr><td>&nbsp;&#x2022;&nbsp;{messageMod}</td></tr>");
					}

					outStream.WriteLine("</table>\n<br>");
				}

				outStream.WriteLine($"Branch: {_changeLog.Name}<br>");

				if (!NoCredit)
					outStream.WriteLine($@"{text}: <a href=""{gitUrl}"">{gitUrl}</a>");

				outStream.WriteLine("</body>\n</html>");
			}
			#endregion

			#region Markdown
			///
			/// Markdown
			///
			else if (outputType == OutputType.Md)
			{
				foreach (var tag in _changeLog.Commits.OrderByDescending(x => x.Key.Date))
				{
					var col = tag.Key.Names.First() == _untagged ? bColU : bCol;

					foreach (var name in tag.Key.Names)
						outStream.WriteLine($"#### <span style=\"background-color:rgb({col.R},{col.G},{col.B});color:rgb({fCol.R},{fCol.G},{fCol.B})\">{name}</span>");

					outStream.WriteLine($"\n**{tag.Key.Date:D}**");

					foreach (var message in tag.Value)
					{
						var messageMod = message.Replace("\n", "  \n&ensp;");

						outStream.WriteLine($"- {messageMod}");
					}
				}

				outStream.WriteLine();

				outStream.WriteLine($"Branch: {_changeLog.Name}<br>");

				if (!NoCredit)
					outStream.WriteLine($"{text}: [{gitUrl}]({gitUrl})");
			}
			#endregion

			#region Rtf
			///
			/// Rtf
			///
			else if (outputType == OutputType.Rtf)
			{
				outStream.WriteLine(@"{\rtf1\ansi{\fonttbl\f0\fCourier New;}");
				outStream.WriteLine($@"{{\colortbl;\red{fCol.R}\green{fCol.G}\blue{fCol.B};\red{bCol.R}\green{bCol.G}\blue{bCol.B};\red{bColU.R}\green{bColU.G}\blue{bColU.B};}}");

				foreach (var tag in _changeLog.Commits.OrderByDescending(x => x.Key.Date))
				{
					var col = tag.Key.Names.First() == _untagged ? 3 : 2;

					foreach (var name in tag.Key.Names)
						outStream.WriteLine($@"{{\pard\li0\highlight1\cf1\highlight{col}\b1  {name} }}");

					outStream.WriteLine($@"\line\b1 {tag.Key.Date:D}\b0\par");

					outStream.WriteLine(@"{\pard\li400");
					foreach (var message in tag.Value)
					{
						var messageMod = message.Replace("\\", "\\'5c"); // Escape rtf identifiers...
						messageMod = messageMod.Replace("{", "\\'7b");
						messageMod = messageMod.Replace("}", "\\'7d");
						messageMod = messageMod.Count(x => x == '\n') > 1 ? messageMod.Replace("\n", "\\line\\tab\n") : messageMod;

						outStream.WriteLine($@"\bullet  {messageMod}\line");
					}

					outStream.WriteLine(@"\par}");
				}

				outStream.WriteLine($@"\fs20Branch: {_changeLog.Name}\line");

				if (!NoCredit)
					outStream.WriteLine($@"\fs20{text}: {{\field{{\*\fldinst HYPERLINK ""{gitUrl}""}}}}\line");

				outStream.WriteLine("}");
			}
			#endregion

			#region Pdf
#if WINDOWS
			else if (outputType == OutputType.Pdf)
			{
				PdfSharpLicense.SetAgplLicense();

				GlobalFontSettings.UseWindowsFontsUnderWindows = true;

				var fontBold = new XFont("Arial", 12, XFontStyleEx.BoldItalic);
				var font = new XFont("Arial", 12, XFontStyleEx.Regular);
				const int yInc = 14;

				var document = new PdfDocument();
				document.Info.Title = "Changelog";
				document.Info.Author = nameof(ChangeLogGenerator);

				PdfPage page = null;
				XGraphics gfx = null;
				int y = 0;

				NewPage();
				foreach (var tag in _changeLog.Commits.OrderByDescending(x => x.Key.Date))
				{
					CheckForPageBreak(y + tag.Value.Count * yInc + 34); // will the current commit run off the page

					var untagged = tag.Key.Names.First() == _untagged;
					var tagName = string.Join(' ', tag.Key.Names);
					var width = tagName.Length * 10;
					
					gfx.DrawRectangle(untagged ? XBrushes.Yellow : XBrushes.LightGreen, new XRect(0, y, width, 20));
					gfx.DrawString(tagName, fontBold, XBrushes.Black, new XRect(0, y, width, 20), XStringFormats.Center);
					y += yInc + 8;
					CheckForPageBreak();

					gfx.DrawString(tag.Key.Date.ToShortDateString(), fontBold, XBrushes.Black, new XRect(0, y, 150, 20), XStringFormats.CenterLeft);
					y += yInc * 2;
					CheckForPageBreak();

					foreach (var item2 in tag.Value)
					{
						gfx.DrawString(item2, font, XBrushes.Black, new XRect(0, y, page.Width.Point, 20), XStringFormats.CenterLeft);
						y += yInc;
						CheckForPageBreak();
					}
					y += yInc;
				}

				void CheckForPageBreak(int offset = 0)
				{
					if ((offset == 0 ? y : offset) > page.Height.Point - yInc)
						NewPage();
				}

				void NewPage()
				{
					page = document.AddPage();
					gfx = XGraphics.FromPdfPage(page);
					y = 0;
				}

				gfx.DrawString("", font, XBrushes.Black, new XRect(0, y, page.Width.Point, 20), XStringFormats.CenterLeft);
				y += yInc;
				gfx.DrawString($"Branch: {_changeLog.Name}", font, XBrushes.Black, new XRect(0, y, page.Width.Point, 20), XStringFormats.CenterLeft);
				y += yInc;

				if (!NoCredit)
				{
					gfx.DrawString($"{text}: {gitUrl}", font, XBrushes.Black, new XRect(0, y, page.Width.Point, 20), XStringFormats.CenterLeft);
					y += yInc;
				}

				document.Save(outFile);
			}
#endif
#endregion

			#region Text
			///
			/// Text
			///
			else
			{
				if (outStream == null)
				{
					var lineCount =
						_changeLog.Commits.Count * 3 // tag + date + spacer
					  + _changeLog.Commits.Sum(x => x.Value.Count)
					  + _changeLog.Commits.Sum(x => x.Value.FindAll(n => n.Contains('\n')).Count)
					  + (NoCredit ? 2 : 4);

					//outStream = new Pager(Console.Out) { LineCount = lineCount };
				}

				foreach (var tag in _changeLog.Commits.OrderByDescending(x => x.Key.Date))
				{
					Console.BackgroundColor = tag.Key.Names.First() == _untagged ? ConsoleColor.DarkYellow : ConsoleColor.DarkGreen;
					Console.ForegroundColor = ConsoleColor.White;

					foreach (var name in tag.Key.Names)
						outStream.Write($" {name} ");

					// https://stackoverflow.com/questions/31140768/console-resetcolor-is-not-resetting-the-line-after-completely
					Console.ResetColor();
					outStream.WriteLine();

					Console.BackgroundColor = ConsoleColor.DarkGray;
					Console.ForegroundColor = ConsoleColor.White;

					outStream.Write($" {tag.Key.Date:D} ");

					Console.ResetColor();
					outStream.WriteLine();

					foreach (var message in tag.Value)
					{
						var messageMod = message.Replace("\n", "\n\t");

						outStream.WriteLine($"  {messageMod}");
					}

					outStream.WriteLine();
				}

				outStream.WriteLine($"Branch: {_changeLog.Name}");

				if (!NoCredit)
				{
					outStream.WriteLine();
					outStream.WriteLine($"{text}: {gitUrl}");
				}
			}
			#endregion
		}
	}
}
