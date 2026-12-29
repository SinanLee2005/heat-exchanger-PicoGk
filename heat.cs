using System.Numerics;
using PicoGK;
using Leap71.ShapeKernel;

namespace ConsoleApp
{
    /// <summary>
    /// 散热器 —— 纺锤形箱体（空壳 + 晶格）+ 表面的彭罗斯加强筋。
    /// </summary>
    public static class myHeat
    {
        // ==================== 全局参数（单位：mm / 度） ====================

        // ---- 箱体 ----
        public const float fBoxHeight        = 150f; // 箱体高度（沿 Z 轴）：15 厘米
        public const float fBoxDiameter      = 200f; // 箱体直径（最粗处）
        public const float fBoxWallThickness = 1.5f; // 箱体壁厚（mm）

        // ---- 晶格 ----
        // static（不是 const）：否则编译器会在编译期把 switch 的 case 1 / 2 判成不可达代码。
        public static int   nLatticeType = 2;    // 晶格类型编号：0 = gyroid，1 = Schwarz P，2 = Schwarz D，3 = Lidinoid，4 = F-RD，5 = I-WP
        public const float fLatticeUnit = 10f;    // 晶格单元尺寸（mm）
        public const float fLatticeWall = 1f;    // 晶格单元壁厚（mm）（再薄就不到 2 个体素了，保持 1）

        // ---- 加强筋（彭罗斯图案） ----
        public static int   nRibType      = 2;   // 加强筋编号：0 = 菱形(P3)，1 = 风筝/飞镖(P2)，2 = 菱形 + 短对角线，3 = 斜向网纹(菱形网格)，4 = 水平环纹(风冷用)
        public const float fRibUnitSize   = 15f; // 加强筋单元大小（铺砌的边长）
        public const float fRibThickness  = 5f;// 加强筋厚度（高出表面的高度）
        public const float fRibWidth      = 1f;// 加强筋宽度（筋在表面上的宽度）
        public const float fRibFadeLength = 10f; // 加强筋在两端渐隐（平滑收尾）的区段长度

        // ---- 热管 / 冷管 ----
        // 圆心都在 z=0 那条直径线上、最大半径的中点：热管在 +R/2，冷管在 −R/2。
        // 半径 = 内半径；外半径 = 半径 + 壁厚；长度上下对称（各一半）。
        public const float fHotPipeRadius  = 10f;   // 热管内半径
        public const float fHotPipeWall    = 2.5f;  // 热管壁厚
        public const float fHotPipeLength  = 175f;  // 热管长度
        public const float fColdPipeRadius = 10f;   // 冷管内半径
        public const float fColdPipeWall   = 1.5f;  // 冷管壁厚
        public const float fColdPipeLength = 175f;  // 冷管长度

        // ---- 支架 ----
        public static bool bSupportTop    = true;   // 上支架（4 片）
        public static bool bSupportBottom = true;   // 下支架（4 片）
        public const float fSupportHoleDia = 10f;   // 支架孔直径（mm）

        // ---- 剖面显示 ----
        public static bool bSection = false;   // true = 沿两管中线所在的平面（y=0）剖开，看内部

        // ==================== 主流程 ====================

        public static void Task()
        {
            Library.Log("生成箱体 + 晶格 + 加强筋 + 热管/冷管 + 支架……");
            Voxels vox = mainBox();
            vox.BoolAdd(penroseStiffener());
            vox.BoolAdd(hotPioe());            // 热管：管壁（管内膜箱体晶格本来就有）
            vox.BoolSubtract(hotPipeShellCut());// 热管穿过箱壳处开口（管腔与箱体内腔连通）
            vox.BoolAdd(coldPipe());           // 冷管：伸出箱体外的管壁（喷嘴）
            vox.BoolSubtract(coldPipeShellCut());// 冷管穿壳处开口（箱内晶格保留给冷却剂）
            vox.BoolAdd(support());            // 支架：上下各 4 片

            // 兜底：把超出上下端面的残余（如果有）切平。
            // 注意 x/y 的范围要把外伸的加强筋包住，否则会把筋切掉；
            // z 的范围要包住热管/冷管（长度可以比箱体长），否则管子会被切短。
            float fTrimXY = fRMax() + fRibThickness + fRibWidth + 5f;
            float fTrimZ  = MathF.Max(fZTop(),
                              0.5f * MathF.Max(fHotPipeLength, fColdPipeLength)) + 1f;
            vox.Trim(new BBox3(
                new Vector3(-fTrimXY, -fTrimXY, -fTrimZ),
                new Vector3( fTrimXY,  fTrimXY,  fTrimZ)));

            // 剖开显示（bSection = true 时）
            if (bSection)
                vox = sectionCut(vox);

            Viewer v = Library.oViewer();
            v.SetGroupMaterial(1, "4A90E2", 0.3f, 0.5f);
            v.Add(vox, 1);
            v.ZoomToFit();
            Library.Log("完成。");
        }

        /// <summary>
        /// 沿两管中线所在的平面（y = 0，即 xz 平面）把模型剖开：只留 y ≥ 0 的一半。
        /// 两个管子的轴线都在 y = 0 上，所以切口正好把两根管都纵向剖开，
        /// 能看到管壁、管内晶格、箱体内腔等内部结构。
        /// </summary>
        public static Voxels sectionCut(Voxels vox)
        {
            float fBigXY = 2f * (fRMax() + fRibThickness + fRibWidth + 10f);
            float fBigZ  = 0.5f * MathF.Max(fHotPipeLength, fColdPipeLength) + 10f;
            vox.Trim(new BBox3(
                new Vector3(-fBigXY, 0f,      -fBigZ),
                new Vector3( fBigXY, fBigXY,   fBigZ)));
            return vox;
        }

        // ==================== 箱体轮廓（mainBox 与加强筋共用） ====================

        private static float fRMax()    => fBoxDiameter * 0.5f;
        private static float fREnd()    => fRMax() * 0.3f;
        private static float fZTop()    => fBoxHeight * 0.5f;
        private static float fZUS()     => fZTop() - fBoxHeight * (1f / 3.5f);   // 上肩 z
        private static float fZLS()     => fZUS()  - fBoxHeight * (1.5f / 3.5f); // 下肩 z
        private static float fZBottom() => fZLS()  - fBoxHeight * (1f / 3.5f);   // 下端 z

        public static Voxels mainBox()
        {
            // ---- 先把纺锤做成"空壳" ----
            Voxels voxOuter = voxBoxOuterShape();
            float fMaxRadius = fRMax();

            // 向内偏移 fBoxWallThickness → 得到内腔（形状是缩小版的纺锤）
            Voxels voxInner = voxOuter.voxOffset(-fBoxWallThickness);

            // 壳 = 外形 − 内腔
            voxOuter.BoolSubtract(voxInner);

            // ---- 壳里填晶格 ----
            // 先造一盒晶格（范围盖住整个纺锤），再裁到内腔里
            BBox3 oBox = new BBox3(
                new Vector3(-fMaxRadius - 1f, -fMaxRadius - 1f, fZBottom() - 1f),
                new Vector3( fMaxRadius + 1f,  fMaxRadius + 1f, fZTop() + 1f));
            Voxels voxLattice = latticeBox(oBox);
            voxLattice.BoolIntersect(voxInner);

            // 壳 + 晶格
            voxOuter.BoolAdd(voxLattice);
            return voxOuter;
        }
        // ==================== 热管 / 冷管 ====================

        /// <summary>竖直圆柱（沿 Z 轴、平头）：圆心 (fCx, fCy)，半径 fRadius，z∈[fZ0, fZ1]。</summary>
        private static Voxels voxCylZ(float fCx, float fCy, float fZ0, float fZ1, float fRadius)
        {
            Lattice lat = new Lattice();
            lat.AddBeam(new Vector3(fCx, fCy, fZ0), fRadius,
                        new Vector3(fCx, fCy, fZ1), fRadius, false);
            return new Voxels(lat);
        }

        /// <summary>
        /// 箱体外形（实心纺锤；上锥台 : 中圆柱 : 下锥台 = 1 : 1.5 : 1）。
        /// 用旋转体隐式函数一次成形（不再拿三根平头梁拼，免得梁端面在肩上留接缝）。
        /// </summary>
        private static Voxels voxBoxOuterShape()
        {
            BBox3 oBox = new BBox3(
                new Vector3(-fRMax() - 1f, -fRMax() - 1f, fZBottom() - 1f),
                new Vector3( fRMax() + 1f,  fRMax() + 1f, fZTop() + 1f));
            return new Voxels(
                new ImplicitSpindle(fRMax(), fREnd(), fZTop(), fZUS(), fZLS(), fZBottom()),
                oBox);
        }

        /// <summary>
        /// 热管：圆心在 +R/2（最大半径的中点）上、沿 Z 轴。
        ///   管壁 = 外圆柱(半径 + 壁厚) − 内圆柱(半径)，两端不封盖（开放）；
        ///   管内腔里装的是箱体同一套晶格（从箱体延申进来，不是新晶格）。
        /// </summary>
        public static Voxels hotPioe()
        {
            float fCx    = fRMax() * 0.5f;          // 圆心：最大半径的中点 +R/2
            float fHalfL = fHotPipeLength * 0.5f;   // 长度上下对称
            float fRout  = fHotPipeRadius + fHotPipeWall;

            Voxels voxOuter = voxCylZ(fCx, 0f, -fHalfL, fHalfL, fRout);
            Voxels voxBore  = voxCylZ(fCx, 0f, -fHalfL, fHalfL, fHotPipeRadius);
            Voxels voxWall  = voxOuter.voxBoolSubtract(voxBore);

            // 管内腔的晶格 = 箱体内腔那套晶格的延申（它本来就已经在箱体内腔里了），
            // 这里不再另外填晶格：伸到箱体外的管口段留空。
            return voxWall;
        }

        /// <summary>
        /// 冷管：圆心在 −R/2、沿 Z 轴，返回管壁实体。
        /// 只在箱体外形以外的那段保留管壁（伸出箱体的喷嘴），箱体内那段管壁去掉，
        /// 这样冷管通道在上下两处与箱体内腔连通（冷却剂从这里进箱体泡晶格）。
        /// 穿壳开口由 coldPipeShellCut() 给出，在 Task 里打开；箱内晶格保留。
        /// </summary>
        public static Voxels coldPipe()
        {
            float fCx    = -fRMax() * 0.5f;         // 圆心：最大半径的中点 −R/2
            float fHalfL = fColdPipeLength * 0.5f;
            float fRout  = fColdPipeRadius + fColdPipeWall;

            Voxels voxOuter = voxCylZ(fCx, 0f, -fHalfL, fHalfL, fRout);
            Voxels voxBore  = voxCylZ(fCx, 0f, -fHalfL, fHalfL, fColdPipeRadius);
            Voxels voxWall  = voxOuter.voxBoolSubtract(voxBore);

            // 去掉箱体外形以内的管壁 → 只剩伸出箱体外的喷嘴段
            Voxels voxBox = voxBoxOuterShape();
            voxWall.BoolSubtract(voxBox);
            return voxWall;
        }

        /// <summary>箱体内腔（外形向内偏移箱体壁厚，跟 mainBox 里的 voxInner 一样）。</summary>
        private static Voxels voxBoxInnerCavity()
        {
            Voxels voxOuter = voxBoxOuterShape();
            return voxOuter.voxOffset(-fBoxWallThickness);
        }

        /// <summary>
        /// 管（热管/冷管）穿过箱壳时要挖开的部分：通道圆柱里"内腔以外"的那段（= 壳带 + 箱外）。
        /// 挖掉它，管腔才和箱体内腔连通；箱体内腔里的晶格不受影响（留着给流体浸泡）。
        /// </summary>
        private static Voxels voxPipeShellCut(float fCx, float fHalfL, float fRadius)
        {
            Voxels voxBore  = voxCylZ(fCx, 0f, -fHalfL, fHalfL, fRadius);
            Voxels voxInner = voxBoxInnerCavity();
            voxBore.BoolSubtract(voxInner);
            return voxBore;
        }

        private static Voxels hotPipeShellCut()
            => voxPipeShellCut(fRMax() * 0.5f, fHotPipeLength * 0.5f, fHotPipeRadius);

        private static Voxels coldPipeShellCut()
            => voxPipeShellCut(-fRMax() * 0.5f, fColdPipeLength * 0.5f, fColdPipeRadius);

        // ==================== 支架（肩部三角撑，上下各 4 片） ====================

        private static float fSupportThick()   => fBoxDiameter * 0.04f;      // 板厚
        private static float fSupportEmbed()   => fBoxWallThickness * 0.5f;  // 埋进壳里的深度
        private static float fSupportHoleR()   => 0.5f * fSupportHoleDia;     // 孔半径 = 全局孔直径的一半

        /// <summary>
        /// 支架：填充上下肩部的三角撑，45°/135°/225°/315° 四个方向各一片（避开 0°/180° 的两根管）。
        /// 上下各一组，由 bSupportTop / bSupportBottom 控制；下组是上组关于 z=0 的镜像。
        /// 每片在子午面 (s,z) 上是一个三角形：内边沿着箱体锥面（稍往壳里埋），
        /// 顶边从箱体顶面水平伸到最大半径 Rmax，外边竖直向下到肩部 zUS，底边回连锥面；
        /// 也就是把“锥台收进去的那个肩角”补满到 Rmax —— 这样侧视投影整体接近矩形（不超出 Rmax）。
        /// 三角形内开一个圆孔（位置按箱体尺寸比例）。所有尺寸都由箱体尺寸算出来。
        /// </summary>
        public static Voxels support()
        {
            float fE = fSupportEmbed();
            float fT = fSupportThick();
            float fHoleR = fSupportHoleR();
            float fZSh = fZUS();
            float fZH = fZTop() - (fZTop() - fZSh) * 0.30f;                  // 孔心高度（沿斜角方向往外上方移）
            float fSH = fREnd() + (fRMax() - fREnd()) * 0.72f;               // 孔心径向位置（沿斜角方向往外上方移）

            BBox3 oBox = new BBox3(
                new Vector3(-fRMax() - 1f, -fRMax() - 1f, fZBottom() - 1f),
                new Vector3( fRMax() + 1f,  fRMax() + 1f, fZTop() + 1f));
            return new Voxels(
                new ImplicitSupports(bSupportTop, bSupportBottom,
                                     fRMax(), fREnd(), fZTop(), fZSh,
                                     fE, fT, fHoleR, fSH, fZH),
                oBox);
        }
        /// <summary>
        /// 生成一种晶格（由 nLatticeType 选种类），铺满给定的包围盒 oBox。
        /// 返回的是"晶格实体"（后面会被裁到需要的区域里）。
        ///   nLatticeType = 0  →  gyroid（ShapeKernel 的 ImplicitGyroid）
        ///   nLatticeType = 1  →  Schwarz P（原始曲面）
        ///   nLatticeType = 2  →  Schwarz D（钻石曲面）
        ///   nLatticeType = 3  →  Lidinoid
        ///   nLatticeType = 4  →  F-RD
        ///   nLatticeType = 5  →  I-WP
        /// 六种都用同样的单元尺寸 fLatticeUnit、单元壁厚 fLatticeWall。
        /// </summary>
        public static Voxels latticeBox(BBox3 oBox)
        {
            float fRatio = ImplicitGyroid.fGetThicknessRatio(fLatticeWall, fLatticeUnit);

            switch (nLatticeType)
            {
                case 0:
                    return new Voxels(new ImplicitGyroid(fLatticeUnit, fRatio), oBox);

                case 1:
                    return new Voxels(new ImplicitSchwarzP(fLatticeUnit, fRatio), oBox);

                case 2:
                    return new Voxels(new ImplicitSchwarzD(fLatticeUnit, fRatio), oBox);

                case 3:
                    return new Voxels(new ImplicitLidinoid(fLatticeUnit, fRatio), oBox);

                case 4:
                    return new Voxels(new ImplicitFRD(fLatticeUnit, fRatio), oBox);

                case 5:
                    return new Voxels(new ImplicitIWP(fLatticeUnit, fRatio), oBox);

                default:
                    throw new ArgumentOutOfRangeException(nameof(nLatticeType),
                        $"不认识的晶格编号：{nLatticeType}");
            }
        }

        // ==================== 加强筋（彭罗斯图案） ====================

        /// <summary>
        /// 生成加强筋体素：在主箱体（纺锤）外表面铺一层彭罗斯图案的凸筋。
        /// 做法：先在"展开面"上生成二维彭罗斯铺砌（边长 = fRibUnitSize），
        /// 再把每条边映射回纺锤外表面（按半径规律卷成圆柱面），
        /// 以"立式墙"的方式做出来：沿每条边密集采样，从表面往外沿法线立起平头短梁
        /// （半径 = fRibWidth/2，高度 = fRibThickness），所以任意厚度都贴着表面。
        ///   nRibType = 0：彭罗斯菱形（P3，粗菱形 + 细菱形）
        ///   nRibType = 1：彭罗斯风筝/飞镖（P2）
        ///   nRibType = 2：P3 菱形 + 每个菱形的短对角线
        ///   nRibType = 3：斜向网纹（两组 ±45° 斜线交叉成菱形网格）
        ///   nRibType = 4：水平环纹（沿周向的整圈环筋，用于风冷）
        /// 彭罗斯生成用 Robinson 黄金三角形替换（每次长度除以 φ）后两两配对成瓷砖。
        /// </summary>
        public static Voxels penroseStiffener()
        {
            if (nRibType == 3) return voxMeshRibs();
            if (nRibType == 4) return voxHorizontalRibs();

            float fMaxR  = fRMax();
            float fHalfW = MathF.PI * fMaxR;     // 展开后宽度的一半 = 半周长
            float fHalfH = fBoxHeight * 0.5f;    // 展开后高度的一半
            float fPhi   = (1f + MathF.Sqrt(5f)) * 0.5f;

            bool bP2 = (nRibType == 1);

            // --- 1) 选择变形次数：铺砌最远半径 = φ^depth × U，要盖住矩形 ---
            float fNeed = 1.15f * MathF.Sqrt(fHalfW * fHalfW + fHalfH * fHalfH);
            int nDepth = 0;
            float fSeedLen = fRibUnitSize;
            while (fSeedLen < fNeed)
            {
                nDepth += 2;
                fSeedLen *= fPhi * fPhi;
            }

            // --- 2) 初始三角形（"sun"） ---
            List<Tri> aTri = new List<Tri>();
            if (!bP2)
            {
                Vector2[] aCorner = new Vector2[5];
                for (int j = 0; j < 5; j++)
                    aCorner[j] = vecDir(36f + 72f * j) * fSeedLen;

                for (int j = 0; j < 5; j++)
                {
                    Vector2 vTip = vecDir(72f * j) * (fSeedLen * fPhi);
                    aTri.Add(new Tri { kind = 1, a = aCorner[(j + 4) % 5], b = vTip, c = Vector2.Zero });
                    aTri.Add(new Tri { kind = 1, a = aCorner[j],                b = vTip, c = Vector2.Zero });
                }
            }
            else
            {
                for (int j = 0; j < 5; j++)
                {
                    Vector2 vTail = vecDir(72f * j) * fSeedLen;
                    aTri.Add(new Tri { kind = 0, a = Vector2.Zero, b = vTail, c = vecDir(72f * j + 36f) * fSeedLen });
                    aTri.Add(new Tri { kind = 0, a = Vector2.Zero, b = vTail, c = vecDir(72f * j - 36f) * fSeedLen });
                }
            }

            // --- 3) 逐层变形（每次长度 /φ），剪掉与矩形不相交的三角形 ---
            for (int d = 0; d < nDepth; d++)
            {
                List<Tri> aNext = new List<Tri>();
                foreach (Tri t in aTri)
                {
                    if (!bTriOverlapRect(t, fHalfW, fHalfH)) continue;
                    if (!bP2) deflateP3(t, aNext);
                    else      deflateP2(t, aNext);
                }
                aTri = aNext;
            }

            // --- 4) 两两配对成瓷砖，收集瓷砖的边 ---
            List<Vector2[]> aTiles = new List<Vector2[]>();
            Dictionary<(int, long, long, long, long), Tri> oMap =
                new Dictionary<(int, long, long, long, long), Tri>();

            foreach (Tri t in aTri)
            {
                Vector2 p = bP2 ? t.a : t.b;
                Vector2 q = bP2 ? t.b : t.c;
                long x1 = nKey(p.X), y1 = nKey(p.Y);
                long x2 = nKey(q.X), y2 = nKey(q.Y);
                if (bLess(x2, y2, x1, y1))
                {
                    (x1, x2) = (x2, x1);
                    (y1, y2) = (y2, y1);
                }
                var key = (t.kind, x1, y1, x2, y2);
                if (oMap.TryGetValue(key, out Tri o))
                {
                    oMap.Remove(key);
                    Vector2[] aQ = bP2
                        ? new Vector2[] { t.a, t.c, t.b, o.c }   // 风筝 / 飞镖
                        : new Vector2[] { t.a, t.b, o.a, t.c };  // 菱形
                    aTiles.Add(aQ);
                }
                else
                {
                    oMap[key] = t;
                }
            }

            // --- 5) 把每条边裁到矩形内，映射到纺锤表面，用梁连起来 ---
            Lattice lat = new Lattice();
            float fRad  = 0.5f * fRibWidth;   // 筋宽的一半（竖梁的半径）
            float fStep = MathF.Max(0.8f, MathF.Min(4f, fRibWidth * 0.6f));
            // 步长要 ≤ 筋宽，竖梁才能连成连续的"墙"；默认宽 3 → 步长 1.8 mm

            foreach (Vector2[] aQ in aTiles)
            {
                for (int i = 0; i < 4; i++)
                    AddRibSegment(lat, aQ[i], aQ[(i + 1) % 4], fHalfW, fHalfH, fMaxR, fRad, fStep);

                if (nRibType == 2)
                {
                    // 菱形 + 短对角线（比较两条对角线，取短的）
                    if (Vector2.Distance(aQ[0], aQ[2]) <= Vector2.Distance(aQ[1], aQ[3]))
                        AddRibSegment(lat, aQ[0], aQ[2], fHalfW, fHalfH, fMaxR, fRad, fStep);
                    else
                        AddRibSegment(lat, aQ[1], aQ[3], fHalfW, fHalfH, fMaxR, fRad, fStep);
                }
            }

            // --- 6) 接缝处补一条直筋（和彭罗斯加强筋同宽、同高、同样两端渐隐） ---
            // 展开面的左/右边界 x = ±fHalfW 卷起来是同一个接缝（θ=0）；在这里立一整条直筋，
            // 免得接缝两侧的彭罗斯边各断各的、看着像缺口。
            AddRibSegment(lat,
                          new Vector2(fHalfW, -fHalfH),
                          new Vector2(fHalfW,  fHalfH),
                          fHalfW, fHalfH, fMaxR, fRad, fStep);

            return new Voxels(lat);
        }

        /// <summary>
        /// 斜向网纹：展开面上两组 ±45° 斜线交叉，卷到纺锤外表形成菱形网格。
        /// 平行线间距取 fRibUnitSize·√2（这样菱形边长 = fRibUnitSize）。
        /// 筋的截面、高度、两端渐隐和其他加强筋一样，接缝处也补一条直筋。
        /// </summary>
        private static Voxels voxMeshRibs()
        {
            float fMaxR  = fRMax();
            float fHalfW = MathF.PI * fMaxR;
            float fHalfH = fBoxHeight * 0.5f;
            float fRad   = 0.5f * fRibWidth;
            float fStep  = MathF.Max(0.8f, MathF.Min(4f, fRibWidth * 0.6f));

            Lattice lat  = new Lattice();
            float fPitch = fRibUnitSize * MathF.Sqrt(2f);   // 平行线截距
            float fM     = fHalfW + fHalfH + 10f;           // 线段伸到矩形外，交给裁剪
            int   n      = (int)MathF.Ceiling((fHalfW + fHalfH) / fPitch);

            for (int k = -n; k <= n; k++)
            {
                float c = k * fPitch;
                // x + z = c
                AddRibSegment(lat, new Vector2(-fM, c + fM), new Vector2(fM, c - fM),
                              fHalfW, fHalfH, fMaxR, fRad, fStep);
                // x − z = c
                AddRibSegment(lat, new Vector2(-fM, c - fM), new Vector2(fM, c + fM),
                              fHalfW, fHalfH, fMaxR, fRad, fStep);
            }

            // 接缝处补一条直筋（同其他筋）
            AddRibSegment(lat, new Vector2(fHalfW, -fHalfH), new Vector2(fHalfW, fHalfH),
                          fHalfW, fHalfH, fMaxR, fRad, fStep);

            return new Voxels(lat);
        }

        /// <summary>
        /// 水平环纹（风冷用）：沿展开面 x 方向铺一组等距水平线，卷到纺锤外就变成整圈环筋；
        /// 环距 = fRibUnitSize，筋截面/高度/渐隐与其他加强筋一致。环本身就是闭合的，不加接缝直筋。
        /// </summary>
        private static Voxels voxHorizontalRibs()
        {
            float fMaxR  = fRMax();
            float fHalfW = MathF.PI * fMaxR;
            float fHalfH = fBoxHeight * 0.5f;
            float fRad   = 0.5f * fRibWidth;
            float fStep  = MathF.Max(0.8f, MathF.Min(4f, fRibWidth * 0.6f));

            Lattice lat  = new Lattice();
            int   n      = (int)MathF.Floor(fHalfH / fRibUnitSize);

            for (int k = -n; k <= n; k++)
            {
                float z = k * fRibUnitSize;
                // 一整圈：x 从 -halfW 到 +halfW（两端在接缝处相接）
                AddRibSegment(lat, new Vector2(-fHalfW, z), new Vector2(fHalfW, z),
                              fHalfW, fHalfH, fMaxR, fRad, fStep);
            }

            return new Voxels(lat);
        }

        // ---------- 加强筋用的内部工具 ----------

        private struct Tri
        {
            public int kind;   // 0 = 锐角金三角(36°)，1 = 钝角金三角(108°)
            public Vector2 a;
            public Vector2 b;
            public Vector2 c;
        }

        private const float fInvPhi = 1f / 1.6180339887498949f;

        private static Vector2 vecDir(float fDeg)
        {
            float fRad = fDeg * MathF.PI / 180f;
            return new Vector2(MathF.Cos(fRad), MathF.Sin(fRad));
        }

        private static void deflateP3(Tri t, List<Tri> aOut)
        {
            if (t.kind == 0)
            {
                Vector2 d = Vector2.Lerp(t.a, t.c, fInvPhi);
                aOut.Add(new Tri { kind = 0, a = t.b, b = t.c, c = d });
                aOut.Add(new Tri { kind = 1, a = d, b = t.a, c = t.b });
            }
            else
            {
                Vector2 e = Vector2.Lerp(t.c, t.b, fInvPhi);
                Vector2 d = Vector2.Lerp(t.c, t.a, fInvPhi);
                aOut.Add(new Tri { kind = 1, a = e, b = t.a, c = t.b });
                aOut.Add(new Tri { kind = 1, a = d, b = t.c, c = e });
                aOut.Add(new Tri { kind = 0, a = e, b = t.a, c = d });
            }
        }

        private static void deflateP2(Tri t, List<Tri> aOut)
        {
            if (t.kind == 0)
            {
                Vector2 d = Vector2.Lerp(t.a, t.b, fInvPhi);
                Vector2 e = Vector2.Lerp(t.c, t.a, fInvPhi);
                aOut.Add(new Tri { kind = 0, a = t.c, b = d, c = t.b });
                aOut.Add(new Tri { kind = 0, a = t.c, b = d, c = e });
                aOut.Add(new Tri { kind = 1, a = e, b = t.a, c = d });
            }
            else
            {
                Vector2 x = Vector2.Lerp(t.b, t.c, fInvPhi);
                aOut.Add(new Tri { kind = 0, a = t.b, b = t.a, c = x });
                aOut.Add(new Tri { kind = 1, a = x, b = t.c, c = t.a });
            }
        }

        private static bool bTriOverlapRect(Tri t, float hw, float hh)
        {
            float xmin = MathF.Min(t.a.X, MathF.Min(t.b.X, t.c.X));
            float xmax = MathF.Max(t.a.X, MathF.Max(t.b.X, t.c.X));
            float ymin = MathF.Min(t.a.Y, MathF.Min(t.b.Y, t.c.Y));
            float ymax = MathF.Max(t.a.Y, MathF.Max(t.b.Y, t.c.Y));
            return !(xmax < -hw || xmin > hw || ymax < -hh || ymin > hh);
        }

        private static long nKey(float f) => (long)Math.Round((double)f * 100.0);  // 精度 0.01 mm

        private static bool bLess(long x1, long y1, long x2, long y2)
        {
            return (x1 < x2) || (x1 == x2 && y1 < y2);
        }

        /// <summary>二维线段裁剪到与矩形求交（Liang–Barsky）。返回是否与矩形相交。</summary>
        private static bool bClip2D(Vector2 p1, Vector2 p2,
                                    float xmin, float xmax, float ymin, float ymax,
                                    out Vector2 q1, out Vector2 q2)
        {
            q1 = Vector2.Zero;
            q2 = Vector2.Zero;
            float t0 = 0f, t1 = 1f;
            float dx = p2.X - p1.X;
            float dy = p2.Y - p1.Y;
            float[] ap = { -dx, dx, -dy, dy };
            float[] aq = { p1.X - xmin, xmax - p1.X, p1.Y - ymin, ymax - p1.Y };

            for (int i = 0; i < 4; i++)
            {
                if (ap[i] == 0f)
                {
                    if (aq[i] < 0f) return false;
                }
                else
                {
                    float r = aq[i] / ap[i];
                    if (ap[i] < 0f)
                    {
                        if (r > t1) return false;
                        if (r > t0) t0 = r;
                    }
                    else
                    {
                        if (r < t0) return false;
                        if (r < t1) t1 = r;
                    }
                }
            }
            q1 = new Vector2(p1.X + t0 * dx, p1.Y + t0 * dy);
            q2 = new Vector2(p1.X + t1 * dx, p1.Y + t1 * dy);
            return true;
        }

        /// <summary>
        /// 加强筋在高度 z 处的渐隐系数（0..1）：
        /// 离上端/下端越近越小，smoothstep 到 0 —— 让筋在到达端面前平滑"沉"进表面。
        /// </summary>
        private static float fRibFade(float z)
        {
            float fDist = MathF.Min(fZTop() - z, z - fZBottom());   // 离最近端面的距离
            if (fDist >= fRibFadeLength) return 1f;
            if (fDist <= 0f) return 0f;
            float t = fDist / fRibFadeLength;
            return t * t * (3f - 2f * t);   // smoothstep
        }

        /// <summary>
        /// 把一段二维线段（展开面上）变成纺锤表面的"立式筋墙"：
        /// 沿线段按步长采样，每个采样点从表面往里埋一点，沿表面法线竖直长出一根
        /// 平头短梁 —— 高度 = fRibThickness·渐隐系数，半径 = fRibWidth/2·渐隐系数。
        /// 这样任意厚度都贴着表面（不再悬空），顶面是平的，宽度由半径决定。
        /// </summary>
        private static void AddRibSegment(Lattice lat, Vector2 p1, Vector2 p2,
                                          float fHalfW, float fHalfH, float fMaxR,
                                          float fRad, float fStep)
        {
            if (!bClip2D(p1, p2, -fHalfW, fHalfW, -fHalfH, fHalfH, out Vector2 c1, out Vector2 c2))
                return;

            float fLen = Vector2.Distance(c1, c2);
            int n = Math.Max(1, (int)MathF.Ceiling(fLen / fStep));
            float fEmbed = MathF.Min(1f, fBoxWallThickness * 0.5f);   // 埋进壁里一点，保证并得上

            for (int k = 0; k <= n; k++)
            {
                Vector2 q = Vector2.Lerp(c1, c2, (float)k / n);
                float s = fRibFade(q.Y);
                float fR = fRad * s;
                float fH = fRibThickness * s;
                if (fR < 0.05f || fH < 0.05f) continue;

                Vector3 vSurf = vecOnSurface(q, fMaxR, out Vector3 vNormal);
                Vector3 vBase = vSurf - vNormal * fEmbed;
                Vector3 vTop  = vSurf + vNormal * fH;

                lat.AddBeam(vBase, fR, vTop, fR, false);   // 平头短梁，立起来的墙
            }
        }

        /// <summary>箱体在高度 z 处的半径（上锥台 / 中圆柱 / 下锥台）。</summary>
        private static float fProfileRadius(float z)
        {
            float fMax = fRMax();
            float fEnd = fREnd();
            float zT = fZTop(), zU = fZUS(), zL = fZLS(), zB = fZBottom();
            if (z >= zU) return fEnd + (fMax - fEnd) * (zT - z) / (zT - zU);
            if (z <= zL) return fEnd + (fMax - fEnd) * (z - zB) / (zL - zB);
            return fMax;
        }

        /// <summary>箱体表面在 (z, θ) 处的外法线。</summary>
        private static Vector3 vecSurfaceNormal(float z, float fTheta)
        {
            float fMax = fRMax();
            float fEnd = fREnd();
            float zT = fZTop(), zU = fZUS(), zL = fZLS(), zB = fZBottom();
            float fSlope;
            if (z >= zU) fSlope = -(fMax - fEnd) / (zT - zU);
            else if (z <= zL) fSlope = (fMax - fEnd) / (zL - zB);
            else fSlope = 0f;
            Vector3 n = new Vector3(MathF.Cos(fTheta), MathF.Sin(fTheta), -fSlope);
            return Vector3.Normalize(n);
        }

        /// <summary>
        /// 把展开面上的二维点 (x, z) 映射到纺锤外表面，同时给出该点的外法线。
        /// 展开宽度 = 周长 2π·fRMax，所以 x∈[-πR, πR] 对应一周。
        /// </summary>
        private static Vector3 vecOnSurface(Vector2 uv, float fMaxR, out Vector3 vecNormal)
        {
            float fU = uv.X + MathF.PI * fMaxR;
            float fTheta = fU / fMaxR;
            float fR = fProfileRadius(uv.Y);
            Vector3 p = new Vector3(fR * MathF.Cos(fTheta), fR * MathF.Sin(fTheta), uv.Y);
            vecNormal = vecSurfaceNormal(uv.Y, fTheta);
            return p;
        }
    }

    /// <summary>
    /// Schwarz P（Primitive）晶格曲面 —— 隐式函数：
    ///     g = cos(kx) + cos(ky) + cos(kz)
    /// 和 ShapeKernel 的 ImplicitGyroid 一个套路：|g| 小于厚度阈值的地方是实体（薄片）。
    /// </summary>
    internal class ImplicitSchwarzP : IImplicit
    {
        private readonly double m_k;     // 2π / 单元尺寸
        private readonly float  m_fT;    // 0.5 × 厚度比

        public ImplicitSchwarzP(float fUnitSize, float fThicknessRatio)
        {
            m_k  = 2.0 * Math.PI / fUnitSize;
            m_fT = 0.5f * fThicknessRatio;
        }

        public float fSignedDistance(in Vector3 vecPt)
        {
            double u = m_k * vecPt.X;
            double v = m_k * vecPt.Y;
            double w = m_k * vecPt.Z;
            double g = Math.Cos(u) + Math.Cos(v) + Math.Cos(w);
            return (float)(Math.Abs(g) - m_fT);
        }
    }

    /// <summary>
    /// Schwarz D（Diamond）晶格曲面 —— 隐式函数：
    ///     g = sin u sin v sin w + sin u cos v cos w
    ///       + cos u sin v cos w + cos u cos v sin w
    /// （u=kx, v=ky, w=kz）；同样是 |g| 小于阈值的地方是实体薄片。
    /// </summary>
    internal class ImplicitSchwarzD : IImplicit
    {
        private readonly double m_k;
        private readonly float  m_fT;

        public ImplicitSchwarzD(float fUnitSize, float fThicknessRatio)
        {
            m_k  = 2.0 * Math.PI / fUnitSize;
            m_fT = 0.5f * fThicknessRatio;
        }

        public float fSignedDistance(in Vector3 vecPt)
        {
            double u = m_k * vecPt.X;
            double v = m_k * vecPt.Y;
            double w = m_k * vecPt.Z;

            double g = Math.Sin(u) * Math.Sin(v) * Math.Sin(w)
                     + Math.Sin(u) * Math.Cos(v) * Math.Cos(w)
                     + Math.Cos(u) * Math.Sin(v) * Math.Cos(w)
                     + Math.Cos(u) * Math.Cos(v) * Math.Sin(w);
            return (float)(Math.Abs(g) - m_fT);
        }
    }

    /// <summary>
    /// Lidinoid 三周期极小曲面（隐式）：
    ///   g = 0.5·[sin u cos(v/2) sin(w/2) + sin v cos(w/2) sin(u/2) + sin w cos(u/2) sin(v/2)]
    ///     − 0.5·[cos u cos v + cos v cos w + cos w cos u]   （u=kx, v=ky, w=kz，k=2π/unit）
    /// 归一化因子 2 让实际壁厚与 Schwarz P 接近；实体取 |g| ≤ 阈值。
    /// </summary>
    internal class ImplicitLidinoid : IImplicit
    {
        private readonly double m_k;
        private readonly float  m_fT;

        public ImplicitLidinoid(float fUnitSize, float fThicknessRatio)
        {
            m_k  = 2.0 * Math.PI / fUnitSize;
            m_fT = 0.5f * fThicknessRatio;
        }

        public float fSignedDistance(in Vector3 vecPt)
        {
            double u = m_k * vecPt.X, v = m_k * vecPt.Y, w = m_k * vecPt.Z;
            double h = 0.5;
            double g =  0.5 * (Math.Sin(u) * Math.Cos(v * h) * Math.Sin(w * h)
                             + Math.Sin(v) * Math.Cos(w * h) * Math.Sin(u * h)
                             + Math.Sin(w) * Math.Cos(u * h) * Math.Sin(v * h))
                      - 0.5 * (Math.Cos(u) * Math.Cos(v)
                             + Math.Cos(v) * Math.Cos(w)
                             + Math.Cos(w) * Math.Cos(u));
            g *= 2.0;
            return (float)(Math.Abs(g) - m_fT);
        }
    }

    /// <summary>
    /// F-RD 三周期极小曲面（隐式）：
    ///   g = 4 cos u cos v cos w − (cos 2u cos 2v + cos 2v cos 2w + cos 2w cos 2u)
    ///   （u=kx, v=ky, w=kz，k=2π/unit）
    /// 归一化因子 0.36 让实际壁厚与 Schwarz P 接近；实体取 |g| ≤ 阈值。
    /// 原来是 Neovius，因为我们的阈值下流道不通，换成 F-RD。
    /// </summary>
    internal class ImplicitFRD : IImplicit
    {
        private readonly double m_k;
        private readonly float  m_fT;

        public ImplicitFRD(float fUnitSize, float fThicknessRatio)
        {
            m_k  = 2.0 * Math.PI / fUnitSize;
            m_fT = 0.5f * fThicknessRatio;
        }

        public float fSignedDistance(in Vector3 vecPt)
        {
            double u = m_k * vecPt.X, v = m_k * vecPt.Y, w = m_k * vecPt.Z;
            double cu = Math.Cos(u), cv = Math.Cos(v), cw = Math.Cos(w);
            double g = 4.0 * cu * cv * cw
                     - (Math.Cos(2.0 * u) * Math.Cos(2.0 * v)
                      + Math.Cos(2.0 * v) * Math.Cos(2.0 * w)
                      + Math.Cos(2.0 * w) * Math.Cos(2.0 * u));
            g *= 0.36;
            return (float)(Math.Abs(g) - m_fT);
        }
    }

    /// <summary>
    /// I-WP 三周期极小曲面（隐式）：
    ///   g = 2(cos u cos v + cos v cos w + cos w cos u) − (cos 2u + cos 2v + cos 2w)
    ///   （u=kx, v=ky, w=kz，k=2π/unit）
    /// 归一化因子 0.31 让实际壁厚与 Schwarz P 接近；实体取 |g| ≤ 阈值。
    /// </summary>
    internal class ImplicitIWP : IImplicit
    {
        private readonly double m_k;
        private readonly float  m_fT;

        public ImplicitIWP(float fUnitSize, float fThicknessRatio)
        {
            m_k  = 2.0 * Math.PI / fUnitSize;
            m_fT = 0.5f * fThicknessRatio;
        }

        public float fSignedDistance(in Vector3 vecPt)
        {
            double u = m_k * vecPt.X, v = m_k * vecPt.Y, w = m_k * vecPt.Z;
            double cu = Math.Cos(u), cv = Math.Cos(v), cw = Math.Cos(w);
            double g = 2.0 * (cu * cv + cv * cw + cw * cu)
                     - (Math.Cos(2.0 * u) + Math.Cos(2.0 * v) + Math.Cos(2.0 * w));
            g *= 0.31;
            return (float)(Math.Abs(g) - m_fT);
        }
    }

    /// <summary>
    /// 支架（肩部三角撑）的隐式函数：上下各 4 片，沿 45°+90k 方向伸出（避开 0°/180° 的两根管）。
    /// 每片位于经过 Z 轴的竖直平面内：子午面 (s,z) 上的四边形（视觉上是个三角形）
    ///   (rEnd−e, zTop) → (rMax, zTop) → (rMax, zUS) → (rMax−e, zUS)
    /// 内边沿锥面往里埋 e；把肩角补到 Rmax，侧视投影接近矩形（不超出 Rmax）。
    /// 再开一个圆孔；板厚 t（侧向坐标 |lat| ≤ t/2）。下支架是上支架关于 z=0 的镜像。
    /// </summary>
    internal class ImplicitSupports : IImplicit
    {
        private readonly bool m_bTop, m_bBot;
        private readonly float m_t;
        private readonly Vector2[] m_aPoly;
        private readonly Vector2 m_holeCtr;
        private readonly float m_holeR;
        private readonly float[] m_aCos = new float[4];
        private readonly float[] m_aSin = new float[4];

        public ImplicitSupports(bool bTop, bool bBot,
                                float rMax, float rEnd, float zTop, float zUS,
                                float e, float t, float holeR, float holeS, float holeZ)
        {
            m_bTop = bTop; m_bBot = bBot; m_t = t; m_holeR = holeR;
            m_holeCtr = new Vector2(holeS, holeZ);
            m_aPoly = new Vector2[]
            {
                new Vector2(rEnd - e, zTop),
                new Vector2(rMax, zTop),
                new Vector2(rMax, zUS),
                new Vector2(rMax - e, zUS),
            };
            for (int k = 0; k < 4; k++)
            {
                float fAng = (45f + 90f * k) * MathF.PI / 180f;
                m_aCos[k] = MathF.Cos(fAng);
                m_aSin[k] = MathF.Sin(fAng);
            }
        }

        private float fFinSdf(float s, float z)
        {
            Vector2 p = new Vector2(s, z);
            float fPoly = fPolySdf2D(p, m_aPoly);
            float fHole = m_holeR - Vector2.Distance(p, m_holeCtr);
            return MathF.Max(fPoly, fHole);
        }

        private static float fPolySdf2D(Vector2 p, Vector2[] aPts)
        {
            int n = aPts.Length;
            float fMinD2 = float.PositiveInfinity;
            bool bIn = false;
            for (int i = 0, j = n - 1; i < n; j = i, i++)
            {
                Vector2 a = aPts[j], b = aPts[i];
                Vector2 ab = b - a;
                float fLen2 = Vector2.Dot(ab, ab);
                float fT = fLen2 > 0f ? Math.Clamp(Vector2.Dot(p - a, ab) / fLen2, 0f, 1f) : 0f;
                Vector2 q = a + ab * fT;
                float fD2 = Vector2.Dot(p - q, p - q);
                if (fD2 < fMinD2) fMinD2 = fD2;
                if ((a.Y > p.Y) != (b.Y > p.Y) &&
                    p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                    bIn = !bIn;
            }
            float fD = MathF.Sqrt(fMinD2);
            return bIn ? -fD : fD;
        }

        public float fSignedDistance(in Vector3 vecPt)
        {
            if (!m_bTop && !m_bBot) return 1e3f;
            float fBest = 1e3f;
            float fz = vecPt.Z;
            for (int k = 0; k < 4; k++)
            {
                float fS = vecPt.X * m_aCos[k] + vecPt.Y * m_aSin[k];
                float fL = -vecPt.X * m_aSin[k] + vecPt.Y * m_aCos[k];
                float fDL = MathF.Abs(fL) - 0.5f * m_t;
                if (m_bTop)
                {
                    float fD = MathF.Max(fDL, fFinSdf(fS, fz));
                    if (fD < fBest) fBest = fD;
                }
                if (m_bBot)
                {
                    float fD = MathF.Max(fDL, fFinSdf(fS, -fz));
                    if (fD < fBest) fBest = fD;
                }
            }
            return fBest;
        }
    }

    /// <summary>
    /// 箱体外形的旋转体隐式函数：
    /// 子午面 (ρ, z) 上是一个凸多边形，顶点
    ///   (0,zBottom) → (rEnd,zBottom) → (rMax,zLS) → (rMax,zUS) → (rEnd,zTop) → (0,zTop)
    /// 三维点换算成 (ρ = √(x²+y²), z) 落在多边形内为负、外为正。
    /// 有符号距离取"到各边外向法线的距离的最大值"（凸多边形常用写法，符号准确）。
    /// </summary>
    internal class ImplicitSpindle : IImplicit
    {
        private readonly float m_rMax, m_rEnd;
        private readonly float m_zTop, m_zUS, m_zLS, m_zBot;

        public ImplicitSpindle(float rMax, float rEnd, float zTop, float zUS, float zLS, float zBot)
        {
            m_rMax = rMax; m_rEnd = rEnd;
            m_zTop = zTop; m_zUS = zUS; m_zLS = zLS; m_zBot = zBot;
        }

        public float fSignedDistance(in Vector3 vecPt)
        {
            float fRho = MathF.Sqrt(vecPt.X * vecPt.X + vecPt.Y * vecPt.Y);
            Vector2 p = new Vector2(fRho, vecPt.Z);

            Vector2[] aPts =
            {
                new Vector2(0f,     m_zBot),
                new Vector2(m_rEnd, m_zBot),
                new Vector2(m_rMax, m_zLS),
                new Vector2(m_rMax, m_zUS),
                new Vector2(m_rEnd, m_zTop),
                new Vector2(0f,     m_zTop),
            };

            float fDist = float.NegativeInfinity;
            int n = aPts.Length;
            // 只取相邻顶点组成的 5 条边（底面、下锥台、圆柱、上锥台、顶面）；
            // 最后一条 (0,zTop)→(0,zBottom) 是旋转轴，不是外表面，不能算进去
            // —— 否则轴附近的 SDF 值会趋近 0，被体素化当表面，生成一根沿轴的细柱。
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 a = aPts[i];
                Vector2 b = aPts[i + 1];
                Vector2 e = b - a;
                Vector2 nrm = Vector2.Normalize(new Vector2(e.Y, -e.X));   // 逆时针顶点序 → 右法线 = 外法线
                float d = Vector2.Dot(p - a, nrm);
                if (d > fDist) fDist = d;
            }
            return fDist;
        }
    }
}
