# Credits - art stream (Dead Valley rework 2, 2026-11-30, ticket ART008)

Every asset below was downloaded by the art stream into `SourceAssets/Rework2/art/<asset>/` (data only, nothing
executed). Unity copies: `Assets/_Project/Art/Rework2/art/` (bark sets, the generated leaf atlas and birch bark, the
generated tree models). All are CC0 1.0 (public domain): commercial use allowed, no attribution required (credited
anyway). No asset, texture, LUT or model from any game was used; the leaf sprays and birch bark are drawn by our own
scripts from the scans below.

## Downloaded

| Asset | Author(s) | Page | Licence | Files | Used for |
|---|---|---|---|---|---|
| Leaf 001 | ambientCG (Lennart Demes) | https://ambientcg.com/view?id=Leaf001 | CC0 | 2K PNG: colour, opacity, normal (GL) | Surface, veins and normal of every leaf in the leaf atlas (`Tools/Blender/leaf_atlas.py`) |
| Jolcham Oak Bark 01 | Charlotte Baglioni (Poly Haven) | https://polyhaven.com/a/jolcham_oak_bark_01 | CC0 | diff, nor_gl, rough (2K JPG) | Oak bark (1 x 2 m) |
| Bark Platanus | Dimitrios Savva (Poly Haven) | https://polyhaven.com/a/bark_platanus | CC0 | diff, nor_gl, rough (2K JPG) | Sycamore bark (1.5 m); its normal and roughness under the generated birch bark |
| Bark Willow 02 | Charlotte Baglioni (Poly Haven) | https://polyhaven.com/a/bark_willow_02 | CC0 | diff, nor_gl, rough (2K JPG) | Ash bark (grey, fissured; 2.15 m set, tiled at 1.4 m) |
| Pine Bark | Dimitrios Savva (Poly Haven) | https://polyhaven.com/a/pine_bark | CC0 | diff, nor_gl, rough (2K JPG) | Scots pine bark (2 m) |
| Knotted Pine Bark | Dimitrios Savva (Poly Haven) | https://polyhaven.com/a/knotted_pine_bark | CC0 | diff, nor_gl, rough (2K JPG) | Norway spruce bark (1.7 m) |
| Bark Brown 02 | Rob Tuytel (Poly Haven) | https://polyhaven.com/a/bark_brown_02 | CC0 | diff, nor_gl, rough (2K JPG) | Shrub and hedge stems |

Total: 7 sets (Leaf 001 and six Poly Haven barks), about 114 MB with the generated files in `SourceAssets/Rework2/art`
(the zips' Blender, USD, DirectX-normal and unused maps were deleted after unpacking; Leaf 002 and 003 were tried and
dropped).

## Generated (ours)

| File | Made by | From |
|---|---|---|
| `DV_LeafAtlas_Albedo.png`, `DV_LeafAtlas_Normal.png` (2048, 4 x 4 twig sprays) | `Tools/Blender/leaf_atlas.py` | Leaf 001 scan, species outlines drawn by the script |
| `DV_Bark_Birch_{diff,nor_gl,rough}.png` | `Tools/Blender/leaf_atlas.py` | Bark Platanus normal/roughness, painted lenticels |
| `Tree_*.fbx`, `Shrub_*.fbx` (22 models, 3 LODs) | `Tools/Blender/tree_gen.py` | Procedural skeletons (MAP002), cards and bark UVs (ART008) |

## Tools
- Blender 5.3 (GPL; tool only, its output is ours), headless.
