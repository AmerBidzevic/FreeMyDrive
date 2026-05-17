# FreeMyDrive

FreeMyDrive is a read-only Windows disk analyzer I built to make storage cleanup less of a guessing game. Instead of digging through folders one by one, I can scan a drive or directory and quickly see what is actually taking up space.

The app does not delete, move, rename, or modify files. It is intentionally inspection-only: scan, review, copy paths, and open folders in File Explorer.

## Features

- Scan any folder or drive from a simple desktop UI
- See exact total size, file count, folder count, skipped folders, largest file, and elapsed scan time
- Browse a folder heat map with high, medium, and low usage markers
- Review the biggest folders with their share of the total scan
- Find the biggest individual files with location, size, type, and modified date
- Inspect the largest files inside a selected folder
- View a file-type pie chart for the scanned location
- Get review suggestions for large folders, cache/build folders, archives, installers, media files, and old large files
- Open folders in File Explorer or copy paths without giving the app any cleanup powers

## Why I Made It

I wanted a fast way to answer a very normal question: where did all my disk space go?

Most cleanup tools either feel too broad, too risky, or too vague. FreeMyDrive takes the safer route. It points me to the folders and files worth reviewing, but the final decision stays with me.

## Tech Stack

- C#
- WPF
- .NET 9
- No third-party packages

## Requirements

- Windows
- .NET 9 SDK for development

## Run From Source

```powershell
dotnet run --project .\FreeMyDrive.Analyzer\FreeMyDrive.Analyzer.csproj
```

## Build

```powershell
dotnet build .\FreeMyDrive.Analyzer\FreeMyDrive.Analyzer.csproj -c Release
```

The release build will be created under:

```text
FreeMyDrive.Analyzer\bin\Release\net9.0-windows\
```

## Safety Model

FreeMyDrive is designed to be read-only.

It can:

- read file and folder metadata
- calculate folder and file sizes
- show paths and metrics
- copy a folder path
- open a folder in File Explorer

It cannot:

- delete files
- move files
- rename files
- modify file contents
- automatically clean anything

## Notes

Some protected folders may be skipped by Windows permissions. The app tracks skipped folders so I can tell when the scan could not access something.

Large folders are marked by relative share of the scan and by absolute size. A folder marked high is not automatically bad; it just means it is one of the first places I should review.
