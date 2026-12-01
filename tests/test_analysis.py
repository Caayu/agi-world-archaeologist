"""Synthetic regression tests; no game installation or proprietary data required."""
import sys
import tempfile
import unittest
from pathlib import Path
import pyarrow as pa
import pyarrow.parquet as pq

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "analysis"))
from common import connect_parquet_views
from spatial.analyze_spatial import points_in_polygons
import numpy as np


class EffectiveViewsTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)

    def tearDown(self):
        self.temp.cleanup()

    def write(self, name, rows):
        p = self.root / name / "fixture.parquet"
        p.parent.mkdir(parents=True, exist_ok=True)
        pq.write_table(pa.Table.from_pylist(rows), p)

    def records(self):
        return [dict(FormKey=k, SourcePlugin=s, LoadOrderIndex=i, IsDeleted=d)
                for k,s,i,d in [("A","Skyrim.esm",0,False), ("A","Update.esm",1,True),
                                ("B","Skyrim.esm",0,False), ("B","Update.esm",1,False),
                                ("C","ccBGSSSE001-Fish.esm",6,False)]]

    def test_tombstone_without_specialized_payload_does_not_resurrect_record(self):
        self.write("records", self.records())
        self.write("cells", [dict(FormKey=k,SourcePlugin="Skyrim.esm",LoadOrderIndex=0,Value=1) for k in ("A","B")]
                   + [dict(FormKey="B",SourcePlugin="Update.esm",LoadOrderIndex=1,Value=2)])
        c=connect_parquet_views(self.root,"official-dlc")
        self.assertEqual([("B",2)],c.execute("SELECT FormKey,Value FROM eff_cells").fetchall())
        self.assertEqual(1,c.execute("SELECT count(*) FROM eff_records WHERE IsDeleted").fetchone()[0])
        c.close()
        c=connect_parquet_views(self.root,"vanilla")
        self.assertEqual(2,c.execute("SELECT count(*) FROM eff_cells").fetchone()[0])
        c.close()

    def test_override_empty_child_collection_excludes_old_children_and_cc(self):
        self.write("records",self.records())
        self.write("npc_definitions",[dict(FormKey=r['FormKey'],SourcePlugin=r['SourcePlugin'],LoadOrderIndex=r['LoadOrderIndex']) for r in self.records() if not r['IsDeleted']])
        self.write("npc_factions",[dict(NpcFormKey="B",SourcePlugin="Skyrim.esm",FactionFormKey="old"),
                                   dict(NpcFormKey="C",SourcePlugin="ccBGSSSE001-Fish.esm",FactionFormKey="cc")])
        c=connect_parquet_views(self.root,"official-dlc")
        self.assertEqual(0,c.execute("SELECT count(*) FROM eff_npc_factions").fetchone()[0])
        c.close()
        c=connect_parquet_views(self.root,"free-cc")
        self.assertEqual([("cc",)],c.execute("SELECT FactionFormKey FROM eff_npc_factions").fetchall())
        c.close()

    def test_free_cc_allowlist_and_conflicting_paths(self):
        self.write("records",self.records())
        self.write("meshes",[dict(MeshPath="meshes\\same.nif",SourceArchive=s,Sha256Hash=h) for s,h in
            [("Skyrim - Animations.bsa","a"),("Skyrim - Meshes0.bsa","b"),("CustomMod.bsa","c")]] +
            [dict(MeshPath="meshes\\external.nif",SourceArchive="CustomMod.bsa",Sha256Hash="d")])
        c=connect_parquet_views(self.root,"free-cc")
        self.assertEqual([("meshes\\same.nif",True)],c.execute("SELECT MeshPath,ArchiveConflict FROM eff_meshes").fetchall())
        c.close()

    def test_disabled_reference_is_preserved_as_a_distinct_state(self):
        self.write("records",self.records())
        self.write("instances",[dict(FormKey="B",SourcePlugin="Update.esm",LoadOrderIndex=1,IsInitiallyDisabled=True)])
        c=connect_parquet_views(self.root,"official-dlc")
        self.assertEqual([(True,)],c.execute("SELECT IsInitiallyDisabled FROM eff_instances").fetchall())
        c.close()

    def test_cached_classifier_corrections_and_quest_candidates(self):
        self.write("records", self.records())
        self.write("base_objects", [dict(FormKey="B",SourcePlugin="Update.esm",LoadOrderIndex=1,
            RecordType="MSTT",EditorId="FXSynthetic",ModelPath="meshes\\effects\\mist.nif",
            SemanticFamily="Marcadores técnicos",SemanticSubfamily="EngineMarker",IsManipulable=True)])
        self.write("quests", [dict(FormKey="B",SourcePlugin="Update.esm",LoadOrderIndex=1,
            IsPlayableQuest=True,HasDisplayName=True,ObjectiveCount=0,StageCount=0)])
        c=connect_parquet_views(self.root,"official-dlc")
        self.assertFalse(c.execute("SELECT IsManipulable FROM eff_base_objects").fetchone()[0])
        self.assertFalse(c.execute("SELECT IsPlayableQuest FROM eff_quests").fetchone()[0])
        self.assertTrue(c.execute("SELECT IsPlayableQuest FROM cached_quests").fetchone()[0])
        c.close()

    def test_unknown_scope_fails_closed(self):
        with self.assertRaises(ValueError):
            connect_parquet_views(self.root,"anniversary-upgrade")

    def test_land_boundary_excludes_distant_background(self):
        xy=np.array([[1,1],[100,100],[-1,1],[3,1]])
        mask=points_in_polygons(xy,[[[0,0],[2,0],[2,2],[0,2]]])
        self.assertEqual([True,False,False,False],mask.tolist())


if __name__ == "__main__":
    unittest.main()
