import argparse
import sqlite3
import tarfile
from contextlib import closing
from datetime import datetime, timezone
from pathlib import Path
from tempfile import TemporaryDirectory


DATABASE_MEMBER = "data/app.db"
LIVE_DATABASE_FILES = {
    DATABASE_MEMBER,
    f"{DATABASE_MEMBER}-wal",
    f"{DATABASE_MEMBER}-shm",
    f"{DATABASE_MEMBER}-journal",
}


def exclude_live_database(member):
    return None if member.name in LIVE_DATABASE_FILES else member


def snapshot_database(database, snapshot):
    with closing(sqlite3.connect(database.as_uri() + "?mode=ro", uri=True)) as source:
        with closing(sqlite3.connect(snapshot)) as destination:
            source.backup(destination)
            if destination.execute("PRAGMA journal_mode = DELETE").fetchone() != ("delete",):
                raise ValueError("could not switch the snapshot to a standalone journal mode")
            if destination.execute("PRAGMA quick_check").fetchall() != [("ok",)]:
                raise ValueError("SQLite integrity check failed")


def backup_data(data_dir, output_dir):
    data_dir = data_dir.expanduser().resolve()
    output_dir = output_dir.expanduser().resolve()
    if output_dir == data_dir or data_dir in output_dir.parents:
        raise ValueError("the output directory must be outside the data directory")

    database = (data_dir / "app.db").resolve()
    if not database.is_file() or database.stat().st_size == 0:
        raise ValueError(f"missing or empty SQLite database: {database}")

    output_dir.mkdir(mode=0o700, parents=True, exist_ok=True)
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    with TemporaryDirectory(prefix=f".clubdoorman-{stamp}-", dir=output_dir) as temporary_dir:
        working_dir = Path(temporary_dir)
        snapshot = working_dir / "app.db"
        temporary_archive = working_dir / "data.tar.gz"
        with tarfile.open(temporary_archive, "w:gz") as archive:
            archive.add(data_dir, arcname="data", filter=exclude_live_database)
            snapshot_database(database, snapshot)
            database_info = archive.gettarinfo(database, arcname=DATABASE_MEMBER)
            database_info.size = snapshot.stat().st_size
            with snapshot.open("rb") as snapshot_file:
                archive.addfile(database_info, snapshot_file)

        temporary_archive.chmod(0o600)
        archive_path = output_dir / f"{working_dir.name[1:]}.tar.gz"
        temporary_archive.replace(archive_path)
        return archive_path


def main():
    parser = argparse.ArgumentParser(
        description="Back up ClubDoorman's data directory to a tar.gz archive.",
        formatter_class=argparse.ArgumentDefaultsHelpFormatter,
    )
    parser.add_argument("--data-dir", type=Path, default=Path("/home/ClubDoorman/data"), help="directory to back up")
    parser.add_argument("--output-dir", type=Path, default=Path.home() / "clubdoorman-backups", help="archive directory")
    args = parser.parse_args()

    try:
        print(backup_data(args.data_dir, args.output_dir))
    except (OSError, ValueError, sqlite3.Error, tarfile.TarError) as error:
        parser.exit(1, f"Backup failed: {error}\n")


if __name__ == "__main__":
    main()
