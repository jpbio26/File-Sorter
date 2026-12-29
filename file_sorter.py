"""CLI file sorter. Preview by default; use --apply to move files."""
import argparse
from datetime import datetime
import os
from pathlib import Path
import shutil
import sys

GROUPS = {
    'Images': 'jpg jpeg png gif webp bmp svg heic tif tiff ico',
    'Videos': 'mp4 mkv mov avi webm m4v wmv',
    'Audio': 'mp3 wav flac aac ogg m4a',
    'Documents': 'pdf doc docx txt rtf odt md',
    'Spreadsheets': 'xls xlsx csv ods',
    'Presentations': 'ppt pptx odp',
    'Archives': 'zip rar 7z tar gz bz2 xz',
    'Code': 'py js ts tsx jsx html css json java c cpp cs sql sh ps1',
    'Installers': 'exe msi msix apk deb rpm',
}
EXTENSIONS = {ext: group for group, extensions in GROUPS.items() for ext in extensions.split()}


def bucket(path, field, granularity):
    info = path.stat()
    if field == 'modified':
        stamp = info.st_mtime
    elif hasattr(info, 'st_birthtime'):
        stamp = info.st_birthtime
    elif sys.platform == 'win32':
        stamp = info.st_ctime
    else:
        raise ValueError('Creation date unavailable; choose --date-field modified.')
    return datetime.fromtimestamp(stamp).strftime(
        {'day': '%Y-%m-%d', 'month': '%Y-%m', 'year': '%Y'}[granularity])


def move_file(source, target):
    target.parent.mkdir(parents=True, exist_ok=True)
    created = False
    try:
        with source.open('rb') as reader, target.open('xb') as writer:
            created = True
            shutil.copyfileobj(reader, writer)
            writer.flush()
            os.fsync(writer.fileno())
        shutil.copystat(source, target)
    except BaseException:
        if created:
            target.unlink()
        raise
    source.unlink()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder', type=Path)
    parser.add_argument('--by', choices=['type', 'date', 'type-date'], default='type')
    parser.add_argument('--date-field', choices=['created', 'modified'], default='created')
    parser.add_argument('--granularity', choices=['day', 'month', 'year'], default='month')
    parser.add_argument('--output', type=Path)
    parser.add_argument('--apply', action='store_true', help='Move files instead of previewing')
    args = parser.parse_args()
    source = args.folder.expanduser().resolve()
    output = args.output.expanduser().resolve() if args.output else source / 'Sorted'
    if not source.is_dir():
        parser.error(f'Not a folder: {source}')
    if output == source or output in source.parents:
        parser.error('Output cannot be the source or its ancestor.')
    plans, reserved = [], set()
    try:
        for path in sorted(source.iterdir(), key=lambda p: p.name.casefold()):
            if (path.is_symlink() or not path.is_file() or path.name.startswith('.')
                    or path.resolve() == Path(__file__).resolve()):
                continue
            parent = output
            if args.by in ('type', 'type-date'):
                parent /= EXTENSIONS.get(path.suffix.lower().lstrip('.'), 'Others')
            if args.by in ('date', 'type-date'):
                parent /= bucket(path, args.date_field, args.granularity)
            target = parent / path.name
            number = 1
            while target.exists() or target.is_symlink() or target in reserved:
                target = parent / f'{path.stem} ({number}){path.suffix}'
                number += 1
            reserved.add(target)
            plans.append((path, target))
    except (OSError, ValueError) as error:
        print(f'Cannot prepare sort: {error}', file=sys.stderr)
        return 1
    print('MOVING FILES' if args.apply else 'PREVIEW ONLY: add --apply to move files')
    failures = 0
    for path, target in plans:
        print(f'{path.name} -> {target}')
        if args.apply:
            try:
                move_file(path, target)
            except OSError as error:
                failures += 1
                print(f'FAILED: {path.name}: {error}', file=sys.stderr)
    print(f'{len(plans)} file(s) planned; {failures} failure(s).')
    return int(bool(failures))


if __name__ == '__main__':
    raise SystemExit(main())
