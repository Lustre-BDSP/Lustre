// Clean-room implementation (pilot 2, batch 4). Written from specs/Dpr.DigFossil.DigBuildupViewManager.GetTexture.spec.md and
// interface/Dpr.DigFossil.DigBuildupViewManager.interface.md only.
using UnityEngine;

namespace Dpr.DigFossil
{
    public partial class DigBuildupViewManager
    {
        public void GetTexture(in int[,] inMap, int x, int y, out Sprite outMain, out Sprite outTop, out Sprite outUnder,
                               out Sprite outTopCorner, out Sprite outUnderCorner)
        {
            outTop = null;
            outUnder = null;
            outTopCorner = null;
            outUnderCorner = null;

            int height = inMap.GetLength(0); // rows (y)
            int width = inMap.GetLength(1);  // columns (x)
            int d = inMap[y, x];
            outMain = sprites[d];

            if (IsCheckTopBuildup(d))
                return;

            bool selfUnder = IsCheckUnderBuildup(d);
            uint bits = 0;

            // Edges: the four direct neighbours (Up = the previous row, Down = the next row).
            for (int side = 0; side < 4; side++)
            {
                int nx = x, ny = y;
                uint underBit, topBit;
                switch (side)
                {
                    case 0: nx = x - 1; underBit = DigBuildupViewManager.Bit.UnderLeft; topBit = DigBuildupViewManager.Bit.TopLeft; break;
                    case 1: nx = x + 1; underBit = DigBuildupViewManager.Bit.UnderRight; topBit = DigBuildupViewManager.Bit.TopRight; break;
                    case 2: ny = y - 1; underBit = DigBuildupViewManager.Bit.UnderUp; topBit = DigBuildupViewManager.Bit.TopUp; break;
                    default: ny = y + 1; underBit = DigBuildupViewManager.Bit.UnderDown; topBit = DigBuildupViewManager.Bit.TopDown; break;
                }
                if (nx < 0 || nx >= width || ny < 0 || ny >= height)
                    continue;
                int nd = inMap[ny, nx];
                if (nd <= 0)
                    continue;
                if (!selfUnder)
                    bits |= underBit;
                if (IsCheckTopBuildup(nd))
                    bits |= topBit;
            }

            // Corners: decided after all edges.
            uint edges = bits;
            for (int corner = 0; corner < 4; corner++)
            {
                int nx, ny;
                uint underBit, topBit, underPair, topPair;
                switch (corner)
                {
                    case 0:
                        nx = x - 1; ny = y - 1;
                        underBit = DigBuildupViewManager.Bit.UnderCornerLeftUp; topBit = DigBuildupViewManager.Bit.TopCornerLeftUp;
                        underPair = DigBuildupViewManager.Bit.UnderLeftUp; topPair = DigBuildupViewManager.Bit.TopLeftUp;
                        break;
                    case 1:
                        nx = x - 1; ny = y + 1;
                        underBit = DigBuildupViewManager.Bit.UnderCornerLeftDown; topBit = DigBuildupViewManager.Bit.TopCornerLeftDown;
                        underPair = DigBuildupViewManager.Bit.UnderLeftDown; topPair = DigBuildupViewManager.Bit.TopLeftDown;
                        break;
                    case 2:
                        nx = x + 1; ny = y - 1;
                        underBit = DigBuildupViewManager.Bit.UnderCornerRightUp; topBit = DigBuildupViewManager.Bit.TopCornerRightUp;
                        underPair = DigBuildupViewManager.Bit.UnderRightUp; topPair = DigBuildupViewManager.Bit.TopRightUp;
                        break;
                    default:
                        nx = x + 1; ny = y + 1;
                        underBit = DigBuildupViewManager.Bit.UnderCornerRightDown; topBit = DigBuildupViewManager.Bit.TopCornerRightDown;
                        underPair = DigBuildupViewManager.Bit.UnderRightDown; topPair = DigBuildupViewManager.Bit.TopRightDown;
                        break;
                }
                if (nx < 0 || nx >= width || ny < 0 || ny >= height)
                    continue;
                int nd = inMap[ny, nx];
                if (nd <= 0)
                    continue;
                if (!selfUnder && (edges & underPair) == 0)
                    bits |= underBit;
                if (IsCheckTopBuildup(nd) && (edges & topPair) == 0)
                    bits |= topBit;
            }

            // All four names first, then the sprites in the order top, under, top corner, under corner.
            string topName = "dig_bld_01_01_" + (bits & DigBuildupViewManager.Bit.Top).ToString("00");
            string underName = "dig_bld_00_01_" + ((bits & DigBuildupViewManager.Bit.Under) >> 4).ToString("00");
            string topCornerName = "dig_bld_01_02_" + ((bits & DigBuildupViewManager.Bit.TopCorner) >> 8).ToString("00");
            string underCornerName = "dig_bld_00_02_" + ((bits & DigBuildupViewManager.Bit.UnderCorner) >> 12).ToString("00");

            // Ours: the overlay sprites through our atlas helper.
            outTop = global::PcPlatform.PcAtlas.GetSprite(atlas, topName);
            outUnder = global::PcPlatform.PcAtlas.GetSprite(atlas, underName);
            outTopCorner = global::PcPlatform.PcAtlas.GetSprite(atlas, topCornerName);
            outUnderCorner = global::PcPlatform.PcAtlas.GetSprite(atlas, underCornerName);
        }
    }
}
