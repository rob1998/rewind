from pathlib import Path
import tempfile, sqlite3, subprocess

with tempfile.TemporaryDirectory() as folder:
    root = Path(folder)
    for name, script in {
        'playback_reporting': """
        create table PlaybackActivity(UserId, DateCreated, ItemName, ItemType, ItemId, PlayDuration, PauseDuration);
        insert into PlaybackActivity values
        (9,'2023-01-01 10:00','Series - s08e01 - Premiere','Episode',901,180,0),
        (9,'2023-01-02 10:00','Remake - s01e01 - Pilot','Episode',902,180,0),
        ('12345678111122223333444444444444','2026-01-01 17:00','Series - s01e02 - Two','Episode',2,200,20),
        ('12345678-1111-2222-3333-444444444444','2025-01-02 12:00','Series - s01e02 - Two','Episode',2,120,0),
        (9,'2025-01-02 13:00','Series - s01e02 - Two','Episode',2,120,0),
        (9,'2025-01-02 14:00','Series - s01e03 - Three','Episode',6,120,0),
        ('12345678-1111-2222-3333-444444444444','2026-01-02 12:00','Film','Movie',1,120,0),
        ('ABCDEFAB-1111-2222-3333-444444444444','2026-01-03 10:00','Peer','Movie',8,180,0),
        ('abcdefab111122223333444444444444','2026-01-03 11:00','Peer','Movie',8,140,20),
        (9,'2026-01-03 12:00','Paused','Movie',1,20,20),
        (9,'2026-01-03 13:00','Bad pause','Movie',1,10,20),
        (99,'2026-01-01 12:00','Private','Movie',4,1800,0);
        with recursive peers(i) as (select 1 union all select i+1 from peers where i<8)
        insert into PlaybackActivity select 100+i,'2026-01-03 08:00','Other','Movie',4,15,0 from peers;
        with recursive peers(i) as (select 1 union all select i+1 from peers where i<9)
        insert into PlaybackActivity select 100+i,'2025-01-03 08:00','Other','Movie',4,15,0 from peers;
        """,
        'legacy': """
        create table PlaybackActivity(UserId, DateCreated, ItemName, ItemType, PlayDuration);
        insert into PlaybackActivity values
        (9,'2024-02-29 17:00','Legacy','Movie',90),
        (9,'2024-03-01 08:00','Legacy','Movie',90),
        (9,'2024-02-30 12:00','Invalid','Movie',9000),
        (9,'2024-02-28 25:00','Invalid','Movie',9000),
        (9,'2024-02-28 12:00','Zero','Movie',0),
        (9,'2024-02-28 12:00','Negative','Movie',-5),
        (9,'2024-02-28 12:00','Audio','Audio',500);
        """,
        'partial': """
        create table MediaItems(Id, SeriesId);
        insert into MediaItems values(2,25);
        """,
        'jellyfin': """
        create table PlaybackActivity(DateCreated DATETIME NOT NULL, UserId TEXT, ItemId TEXT,
            ItemType TEXT, ItemName TEXT, PlaybackMethod TEXT, ClientName TEXT, DeviceName TEXT, PlayDuration INT);
        insert into PlaybackActivity(DateCreated,UserId,ItemId,ItemType,ItemName,PlayDuration) values
        ('2026-12-31 23:59:59.9999999','12345678111122223333444444444444',
        'abcd1234111122223333444444444444','Episode','Series - s01e02 - Two',180),
        ('2026-01-01T00:00:00Z','{12345678-1111-2222-3333-444444444444}',
        'abcd1234111122223333444444444445','Episode','Series - s01e01 - One',120),
        ('2026-01-01 00:00:01','0','1','Movie','Other user',900),
        ('2027-01-01 00:00:01','12345678111122223333444444444444','2','Movie','Next year',900);
        """,
        'library': """
        create table MediaItems(Id,SeriesId,Name);
        insert into MediaItems values(6,25,'Three'),(1,0,'Film'),(2,25,'Two'),(25,0,'Series'),(3,0,'Actor'),(4,0,'Genre'),(5,0,'Studio');
        alter table MediaItems add column Type integer;
        update MediaItems set Type=6 where Id=25;
        insert into MediaItems values(26,0,'Remake',6),(27,0,'Remake',6);
        alter table MediaItems add column PremiereDate integer default 1767225600;
        alter table MediaItems add column DateCreated integer default 1767225600;
        create table ItemLinks2(ItemId,Type,LinkedId);
        insert into ItemLinks2 values(25,2,4),(1,3,5);
        create table ItemPeople2(ItemId,PersonType,PersonId);
        insert into ItemPeople2 values(25,0,3),(25,0,3),(1,0,3);
        """
    }.items():
        db = sqlite3.connect(root / (name+'.db'))
        db.executescript(script)
        db.close()
    before = [p.read_bytes() for p in sorted(root.glob('*.db'))]
    subprocess.run(['dotnet','run','--project',str(Path(__file__).parent/'Smoke.csproj'),'--',folder],check=True)
    assert before == [p.read_bytes() for p in sorted(root.glob('*.db'))]
