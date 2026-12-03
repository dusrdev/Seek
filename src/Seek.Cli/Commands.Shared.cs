using Seek.Core;

namespace Seek.Cli;

internal static partial class Commands {
	private static FileSystemSearch CreateFileSystemSearch(
		SearchParameters parameters,
		CancellationToken cancellationToken) {
		return new FileSystemSearch(new SearchOptions {
			Query = parameters.Query,
			Root = parameters.Root,
			Regex = parameters.Regex,
			CaseSensitive = parameters.CaseSensitive,
			AttributesToSkip = GetAttributesToSkip(parameters.Hidden || parameters.All, parameters.System || parameters.All),
			SearchType = GetSearchType(parameters.Files, parameters.Directories)
		}, cancellationToken);
	}

	private static SearchType GetSearchType(bool files, bool directories) {
		return (files, directories) switch {
			(true, false) => SearchType.Files,
			(false, true) => SearchType.Directories,
			_ => SearchType.FilesAndDirectories
		};
	}

	private static FileAttributes GetAttributesToSkip(bool hidden, bool system) {
		FileAttributes attributesToSkip = FileAttributes.ReparsePoint;

		if (!hidden) {
			attributesToSkip |= FileAttributes.Hidden;
		}

		if (!system) {
			attributesToSkip |= FileAttributes.System;
		}

		return attributesToSkip;
	}
}
