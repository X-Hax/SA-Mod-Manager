using Avalonia.Data.Converters;
using SAMM.Configuration.Codes;
using System;
using System.Globalization;

namespace SAMM.App.Converters
{
	public class GameCodeDescriptionConverter : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			GameCode entry = value as GameCode;
			if (entry != null)
				return entry.Description;
			else
				return string.Empty;
		}

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			throw new NotImplementedException();
		}
	}
}
