using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Properties;
using CodeWalker.Rendering;
using CodeWalker.Utils;
using CodeWalker.World;
using SharpDX;
using SharpDX.Direct3D11;
using SharpDX.XInput;
using Color = SharpDX.Color;

namespace CodeWalker
{
    public partial class CustomPedsForm : Form, DXForm
    {
        public Form Form { get { return this; } } //for DXForm/DXManager use

        public Renderer Renderer = null;
        public object RenderSyncRoot { get { return Renderer.RenderSyncRoot; } }

        public volatile bool formopen = false;

        public bool isLoading = true;
        volatile bool running = false;
        volatile bool pauserendering = false;
        //volatile bool initialised = false;

        Stopwatch frametimer = new Stopwatch();
        Camera camera;
        Timecycle timecycle;
        Weather weather;
        Clouds clouds;

        Entity camEntity = new Entity();


        bool MouseLButtonDown = false;
        bool MouseRButtonDown = false;
        int MouseX;
        int MouseY;
        System.Drawing.Point MouseDownPoint;
        System.Drawing.Point MouseLastPoint;

        public GameFileCache GameFileCache { get; } = new GameFileCache(Settings.Default.CacheSize, Settings.Default.CacheTime, GTAFolder.CurrentGTAFolder, Settings.Default.DLC, false, "levels;anim;audio;data;");


        InputManager Input = new InputManager();


        bool initedOk = false;



        bool toolsPanelResizing = false;
        int toolsPanelResizeStartX = 0;
        int toolsPanelResizeStartLeft = 0;
        int toolsPanelResizeStartRight = 0;


        public string PedModel = "mp_f_freemode_01";
        Ped SelectedPed = new Ped();
        public Dictionary<string, Drawable> SavedDrawables = new Dictionary<string, Drawable>();
        public Dictionary<string, Drawable> LoadedDrawables = new Dictionary<string, Drawable>();
        public Dictionary<Drawable, TextureDictionary> LoadedTextures = new Dictionary<Drawable, TextureDictionary>();
        public Dictionary<Drawable, TextureDictionary> SavedTextures = new Dictionary<Drawable, TextureDictionary>();

        string liveTexturePath = null;
        DateTime liveTextureLastWriteTime;
        Texture LiveTexture = new Texture();

        List<List<ComponentComboItem>> ComponentComboBoxes;
        private Dictionary<string, List<VertexTypePC>> floorVerticesDict = new Dictionary<string, List<VertexTypePC>>();
        private readonly Vector3[] floorVertices = new Vector3[]
        {
            new Vector3(-1.0f, 1.0f, -1.0f),
            new Vector3(1.0f, -1.0f, -1.0f),
            new Vector3(1.0f, 1.0f,  -1.0f),

            new Vector3(-1.0f, 1.0f, -1.0f),
            new Vector3(-1.0f, -1.0f, -1.0f),
            new Vector3(1.0f, -1.0f, -1.0f),

            new Vector3(-1.0f, 1.0f, -1.0f),
            new Vector3(1.0f, 1.0f,  -1.0f),
            new Vector3(1.0f, -1.0f, -1.0f),

            new Vector3(-1.0f, 1.0f, -1.0f),
            new Vector3(1.0f, -1.0f, -1.0f),
            new Vector3(-1.0f, -1.0f, -1.0f)
        };

        private bool highheelvaluechanged = false;
        private bool renderOnlySelected = false;

        private List<string> CustomAnimationPaths = new List<string>();
        private Dictionary<string, YcdFile> CustomAnimations = new Dictionary<string, YcdFile>();
        private bool _suppressClipDictEvent = false;
        private readonly HashSet<string> _hiddenComponentNodeNames = new HashSet<string>();


        private System.Windows.Forms.Timer autoRotateTimer;
        private float autoRotateAngle = 0f;
        private const float AutoRotateSpeed = 1.0f;

        private volatile bool _inputsUpdatePending;
        private Throttler throttler;
        private string _activePresetName = null;

        public class ComponentComboItem
        {
            public MCPVDrawblData DrawableData { get; set; }
            public int AlternativeIndex { get; set; }
            public int TextureIndex { get; set; }
            public ComponentComboItem(MCPVDrawblData drawableData, int altIndex = 0, int textureIndex = -1)
            {
                DrawableData = drawableData;
                AlternativeIndex = altIndex;
                TextureIndex = textureIndex;
            }
            public override string ToString()
            {
                if (DrawableData == null) return TextureIndex.ToString();
                var itemname = DrawableData.GetDrawableName(AlternativeIndex);
                if (DrawableData.TexData?.Length > 0) return itemname + " + " + DrawableData.GetTextureSuffix(TextureIndex);
                return itemname;
            }
            public string DrawableName
            {
                get
                {
                    return DrawableData?.GetDrawableName(AlternativeIndex) ?? "error";
                }
            }
            public string TextureName
            {
                get
                {
                    return DrawableData?.GetTextureName(TextureIndex);
                }
            }
        }

        public CustomPedsForm()
        {

            InitializeComponent();

            ComponentComboBoxes = new List<List<ComponentComboItem>>
            {
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
                new List<ComponentComboItem>(),
            };

            throttler = new Throttler(1000);

            Renderer = new Renderer(this, GameFileCache);
            camera = Renderer.camera;
            timecycle = Renderer.timecycle;
            weather = Renderer.weather;
            clouds = Renderer.clouds;

            initedOk = Renderer.Init();

            Renderer.controllightdir = !Settings.Default.Skydome;
            Renderer.rendercollisionmeshes = false;
            Renderer.renderclouds = false;
            Renderer.rendermoon = true;
            Renderer.renderskeletons = false;
            Renderer.SelectionFlagsTestAll = true;
            Renderer.swaphemisphere = true;

            Renderer.renderskydome = false;
            Renderer.renderhdtextures = true;

            autoRotateTimer = new System.Windows.Forms.Timer();
            autoRotateTimer.Interval = 16; // About 60 FPS
            autoRotateTimer.Tick += AutoRotateTimer_Tick;

            ApplyTexts();
        }

        /// <summary>
        /// Sets all user-facing texts from PvLang. Called after InitializeComponent
        /// and again whenever the host application switches UI language.
        /// </summary>
        public void ApplyTexts()
        {
            ToolsPedTabPage.Text = PvLang.T("Pv_TabPed");
            ToolsModelsTabPage.Text = PvLang.T("Pv_TabModels");
            ToolsTexturesTabPage.Text = PvLang.T("Pv_TabTextures");
            ToolsOptionsTabPage.Text = PvLang.T("Pv_TabOptions");
            ToolsCameraTabPage.Text = PvLang.T("Pv_TabCamera");

            label3.Text = PvLang.T("Pv_Ped");
            label13.Text = PvLang.T("Pv_Custom");
            label12.Text = PvLang.T("Pv_PolygonCount");
            label9.Text = PvLang.T("Pv_VertexCount");
            label8.Text = PvLang.T("Pv_SelectedDrawable");
            label2.Text = PvLang.T("Pv_PlaybackSpeed");
            EnableAnimationCheckBox.Text = PvLang.T("Pv_EnableAnimation");
            EnableRootMotionCheckBox.Text = PvLang.T("Pv_EnableRootMotion");
            label23.Text = PvLang.T("Pv_Animation");
            label22.Text = PvLang.T("Pv_Clip");
            label21.Text = PvLang.T("Pv_ClipDict");
            Save_defaultComp.Text = PvLang.T("Pv_SaveAsDefault");

            groupBox1.Text = PvLang.T("Pv_LiveTexturePreview");
            diffuseRadio.Text = PvLang.T("Pv_Diffuse");
            normalRadio.Text = PvLang.T("Pv_Normal");
            specularRadio.Text = PvLang.T("Pv_Specular");
            liveTxtButton.Text = Renderer.LiveTextureEnabled ? PvLang.T("Pv_Disable") : PvLang.T("Pv_Enable");

            OnlySelectedCheckBox.Text = PvLang.T("Pv_OnlySelectedDrawable");
            AutoRotatePedCheckBox.Text = PvLang.T("Pv_AutoRotatePed");
            floorCheckbox.Text = PvLang.T("Pv_EnableFloor");
            label7.Text = PvLang.T("Pv_EmptyModelHint", "0");
            label6.Text = PvLang.T("Pv_EmptyModelHint", "0");
            label5.Text = PvLang.T("Pv_EmptyModelHint", "13");
            label4.Text = PvLang.T("Pv_EmptyModelHint", "13");
            label1.Text = PvLang.T("Pv_EmptyModelHint", "12");
            WireframeCheckBox.Text = PvLang.T("Pv_Wireframe");
            SkeletonsCheckBox.Text = PvLang.T("Pv_ShowSkeletons");
            ShadowsCheckBox.Text = PvLang.T("Pv_Shadows");
            HDRRenderingCheckBox.Text = PvLang.T("Pv_HdrRendering");
            label11.Text = PvLang.T("Pv_TexSampler");
            label10.Text = PvLang.T("Pv_RenderMode");
            label14.Text = PvLang.T("Pv_TexCoords");
            label19.Text = PvLang.T("Pv_TimeOfDay");
            ControlLightDirCheckBox.Text = PvLang.T("Pv_ControlLightDirection");
            StatusBarCheckBox.Text = PvLang.T("Pv_StatusBar");
            ErrorConsoleCheckBox.Text = PvLang.T("Pv_ErrorConsole");

            label100.Text = PvLang.T("Pv_Position");
            label101.Text = PvLang.T("Pv_Rotation");
            label102.Text = PvLang.T("Pv_Distance");
            btn_addCameraPreset.Text = PvLang.T("Pv_AddPreset");
            btn_restartCamera.Text = PvLang.T("Pv_ResetCamera");

            StatsLabel.Text = PvLang.T("Pv_Geometries", "0");

            ApplyLayout();
        }

        // The designer uses fixed pixel positions tuned for the English labels. Translated
        // labels can be much wider and would cover the control to their right, so the
        // controls are repositioned from the measured (AutoSize) label widths.
        private readonly Dictionary<Control, int[]> _origBounds = new Dictionary<Control, int[]>();

        private int[] GetOrigBounds(Control c)
        {
            int[] b;
            if (!_origBounds.TryGetValue(c, out b))
            {
                b = new[] { c.Left, c.Top, c.Width, c.Height };
                _origBounds[c] = b;
            }
            return b;
        }

        private void ApplyLayout()
        {
            // Ped tab
            AlignAfterLabel(label3, PedNameComboBox);
            AlignAfterLabel(label21, ClipDictComboBox);
            AlignAfterLabel(label22, ClipComboBox);
            AlignAfterLabel(label13, CustomAnimComboBox, 5, 70, button1.Left - 4);
            MoveAfterLabel(label2, PlaybackSpeedLabel);
            MoveAfterLabel(label9, VertexCountText);
            MoveAfterLabel(label12, PolygonCountText);
            LayoutAnimationCheckBoxes();

            // Options tab
            AlignAfterLabel(label10, RenderModeComboBox);
            AlignAfterLabel(label11, TextureSamplerComboBox);
            AlignAfterLabel(label14, TextureCoordsComboBox);
            MoveAfterLabel(label19, TimeOfDayLabel);
            LayoutFloorCheckBox();
            LayoutStatusBarRow();
            FitButtonWidth(Save_defaultComp);

            // Camera tab
            AlignAfterLabel(label100, CameraPositionTextBox);
            AlignAfterLabel(label101, CameraRotationTextBox);
            AlignAfterLabel(label102, CameraDistanceTextBox);
            FitButtonWidth(btn_addCameraPreset);
            FitButtonWidth(btn_restartCamera);
            CameraSavePresetTextBox.Left = btn_addCameraPreset.Right + 6;
            CameraSavePresetTextBox.Width = Math.Max(40, ToolsCameraTabPage.ClientSize.Width - 4 - CameraSavePresetTextBox.Left);

            // Textures tab
            FitButtonWidth(liveTxtButton);
        }

        // Places a control right after its AutoSize label; keeps the original designer
        // position when the label is short enough, and shrinks the control to fit the page.
        private void AlignAfterLabel(Label label, Control ctrl, int gap = 5, int minWidth = 70, int limit = -1)
        {
            var orig = GetOrigBounds(ctrl);
            int maxRight = limit > 0 ? limit : ctrl.Parent.ClientSize.Width - 4;
            int left = Math.Max(orig[0], label.Right + gap);
            if (left + minWidth > maxRight)
            {
                left = Math.Max(orig[0], maxRight - minWidth);
            }
            int width = Math.Min(Math.Max(orig[2], minWidth), Math.Max(minWidth, maxRight - left));
            ctrl.Left = left;
            ctrl.Width = width;
        }

        private void MoveAfterLabel(Label label, Control ctrl, int gap = 5)
        {
            var orig = GetOrigBounds(ctrl);
            ctrl.Left = Math.Max(orig[0], label.Right + gap);
        }

        private void FitButtonWidth(Button btn)
        {
            var orig = GetOrigBounds(btn);
            int maxRight = btn.Parent.ClientSize.Width - 4;
            int textWidth = TextRenderer.MeasureText(btn.Text, btn.Font).Width + 14;
            int width = Math.Max(orig[2], textWidth);
            width = Math.Min(width, Math.Max(orig[2], maxRight - btn.Left));
            btn.Width = width;
        }

        // "Enable animation" and "Enable root motion" share one row; wrap the second
        // checkbox onto a new line and push the block below down when they no longer fit.
        private void LayoutAnimationCheckBoxes()
        {
            var origAnim = GetOrigBounds(EnableAnimationCheckBox);
            var origRoot = GetOrigBounds(EnableRootMotionCheckBox);
            int pageRight = ToolsPedTabPage.ClientSize.Width - 4;
            int rootLeft = EnableAnimationCheckBox.Right + 10;
            bool wrap = rootLeft + EnableRootMotionCheckBox.Width > pageRight;

            if (wrap)
            {
                EnableRootMotionCheckBox.Left = origAnim[0];
                EnableRootMotionCheckBox.Top = origAnim[1] + 20;
            }
            else
            {
                EnableRootMotionCheckBox.Left = Math.Max(origRoot[0], rootLeft);
                EnableRootMotionCheckBox.Top = origRoot[1];
            }

            int shift = wrap ? 20 : 0;
            Control[] block =
            {
                label21, ClipDictComboBox, label22, ClipComboBox, label13,
                CustomAnimComboBox, button1, label2, PlaybackSpeedLabel, PlaybackSpeedTrackBar
            };
            foreach (var c in block)
            {
                c.Top = GetOrigBounds(c)[1] + shift;
            }
        }

        // "Enable floor" sits to the right of the HDR checkbox; move it further right
        // (or right-align it) so a longer translated HDR label does not cover it.
        private void LayoutFloorCheckBox()
        {
            var orig = GetOrigBounds(floorCheckbox);
            int pageRight = ToolsOptionsTabPage.ClientSize.Width - 4;
            int left = Math.Max(orig[0], HDRRenderingCheckBox.Right + 8);
            if (left + floorCheckbox.Width > pageRight)
            {
                left = Math.Max(orig[0], pageRight - floorCheckbox.Width);
            }
            floorCheckbox.Left = left;
        }

        // Bottom row: status bar checkbox and error console checkbox. Keep the error
        // console inside the page and clear of the status bar label; move it left
        // instead of clipping when its translated text is wider than the original.
        private void LayoutStatusBarRow()
        {
            var orig = GetOrigBounds(ErrorConsoleCheckBox);
            int pageRight = ToolsOptionsTabPage.ClientSize.Width - 4;
            int left = Math.Min(orig[0], pageRight - ErrorConsoleCheckBox.Width);
            left = Math.Max(left, StatusBarCheckBox.Right + 8);
            ErrorConsoleCheckBox.Left = Math.Max(4, left);
        }

        private static string SelectedNodeName(string drawableName) => PvLang.T("Pv_SelectedNode", drawableName);
        private static string SavedNodeName(string drawableName) => PvLang.T("Pv_SavedNode", drawableName);
        private static bool IsSelectedNodeName(string text) => text.StartsWith(PvLang.T("Pv_SelectedNode", "{0}").Split('{')[0]);
        private static bool IsSavedNodeName(string text) => text.StartsWith(PvLang.T("Pv_SavedNode", "{0}").Split('{')[0]);

        public override void Refresh()
        {
            base.Refresh();
            UpdateModelsUI();
        }

        public void InitScene(Device device)
        {
            int width = ClientSize.Width;
            int height = ClientSize.Height;

            try
            {
                Renderer.DeviceCreated(device, width, height);
            }
            catch (Exception ex)
            {
                MessageBox.Show(PvLang.T("Pv_ShaderError") + "\n" + ex.ToString());
                return;
            }


            SetDefaultCameraPosition();

            Renderer.shaders.deferred = false; //no point using this here yet
            Renderer.shaders.AnisotropicFiltering = true;
            Renderer.shaders.hdr = false;

            LoadSettings();


            formopen = true;
            var contentThread = new Thread(new ThreadStart(ContentThread));
            contentThread.IsBackground = true;
            contentThread.Start();

            frametimer.Start();

            floorVerticesDict = new Dictionary<string, List<VertexTypePC>>
            {
                { "DrawableFloor", CreateFloorVertices(new Color(50, 50, 50, 255)) },
                { "PreviewFloor", CreateFloorVertices(new Color(90, 90, 90, 255)) }
            };
        }

        private List<VertexTypePC> CreateFloorVertices(Color color)
        {
            var verticesList = new List<VertexTypePC>(floorVertices.Length);
            uint colorValue = (uint)color.ToRgba();

            foreach (var vertex in floorVertices)
            {
                verticesList.Add(new VertexTypePC
                {
                    Position = vertex,
                    Colour = colorValue
                });
            }

            return verticesList;
        }

        public void CleanupScene()
        {
            pauserendering = true;
            formopen = false;

            int count = 0;
            while (running && (count < 5000))
            {
                Thread.Sleep(1);
                count++;
            }

            Renderer.DeviceDestroyed();
        }

        public void RenderScene(DeviceContext context)
        {
            float elapsed = (float)frametimer.Elapsed.TotalSeconds;
            frametimer.Restart();

            if (pauserendering) return;

            try
            {
                GameFileCache.BeginFrame();

                if (!Monitor.TryEnter(Renderer.RenderSyncRoot, 50))
                { return; }

                try
                {
                    throttler.Throttle(() => UpdateCameraInputs());

                    UpdateControlInputs(elapsed);

                    Renderer.Update(elapsed, MouseLastPoint.X, MouseLastPoint.Y);

                    Renderer.BeginRender(context);

                    Renderer.RenderSkyAndClouds();

                    RenderSelectedItems();

                    RenderFloor();

                    Renderer.SelectedDrawable = null;

                    Renderer.RenderPed(SelectedPed);

                    Renderer.RenderQueued();

                    Renderer.RenderFinalPass();

                    Renderer.EndRender();

                    Monitor.Exit(Renderer.RenderSyncRoot);
                }
                catch
                {
                    if (Monitor.IsEntered(Renderer.RenderSyncRoot))
                    {
                        Monitor.Exit(Renderer.RenderSyncRoot);
                    }
                    throw;
                }
            }
            catch (Exception ex)
            {
                pauserendering = true;
                UpdateStatus($"Rendering error - preview paused");
                LogError($"3D Preview rendering crashed: {ex.Message}");
            }
        }

        private void RenderSelectedItems()
        {
            var loadedDrawables = LoadedDrawables.Values.ToList().Take(20);
            foreach(var drawable in loadedDrawables)
            {
                if (LoadedTextures.TryGetValue(drawable, out var texture))
                {
                    TryRenderSelectedItem(drawable, texture);
                }
            }

            if (SavedDrawables.Count > 0)
            {
                var savedDrawables = SavedDrawables.Values.ToList();
                foreach (var drawable in savedDrawables)
                {
                    if (LoadedDrawables.TryGetValue(drawable.Name, out var loadedDrawable) && loadedDrawable.Name.Equals(drawable.Name))
                    {
                        continue;
                    }
                    if (!SavedTextures.ContainsKey(drawable))
                    {
                        continue;
                    }

                    TryRenderSelectedItem(drawable, SavedTextures[drawable]);
                }
            }
        }

        private void TryRenderSelectedItem(Drawable d, TextureDictionary t)
        {
            try
            {
                RenderSelectedItem(d, t);
            }
            catch (Exception ex)
            {
                LoadedTextures.Remove(d);
                SavedTextures.Remove(d);

                if (Renderer.SelDrawable == d)
                {
                    Renderer.SelDrawable = null;
                    Renderer.SelectedDrawable = null;
                    Renderer.renderfloor = false;
                    Renderer.SelectedDrawableChanged = false;
                }

                LogError($"Skipped drawable '{d?.Name ?? "unknown"}' in 3D preview: {ex.Message}");
            }
        }

        private void RenderSelectedItem(Drawable d, TextureDictionary t)
        {
            // dirty hack to render drawable only when all other drawables are rendered, it fixes issue that props sometimes are not rendered attached to the head
            if (Renderer.RenderedDrawablesDict.Count < 4) return;

            var isProp = d.Name.StartsWith("p_");
            d.Owner = SelectedPed;

            if(d.Skeleton == null || d.Skeleton.Bones == null || d.Skeleton.Bones.Items.Length == 0)
            {
                var pedSkeleton = GetSelectedPedSkeleton();
                if (pedSkeleton == null)
                {
                    return;
                }

                d.Skeleton = pedSkeleton.Clone();
            }

            if(liveTexturePath != null)
            {
                var files = Directory.GetFiles(liveTexturePath, "*.dds");
                if(files.Length > 0)
                {
                    var file = files[0];
                    var fileinfo = new FileInfo(file);
                    var lastwritetime = fileinfo.LastWriteTime;
                    
                    if (lastwritetime > liveTextureLastWriteTime)
                    {
                        liveTextureLastWriteTime = lastwritetime;

                        LiveTexture = DDSIO.GetTexture(File.ReadAllBytes(file));

                    }
                    Renderer.RenderDrawable(d, null, SelectedPed.RenderEntity, 0, null, LiveTexture, SelectedPed.AnimClip, null, null, isProp, true);
                }
                return;
            }

            if(t.Textures.data_items.Count() == 0)
            {
                return;
            }

            Renderer.RenderDrawable(d, null, SelectedPed.RenderEntity, 0, t, t.Textures.data_items[0], SelectedPed.AnimClip, null, null, isProp, true);
        }

        private Skeleton GetSelectedPedSkeleton()
        {
            if (SelectedPed?.Skeleton?.Bones?.Items != null)
            {
                return SelectedPed.Skeleton;
            }

            if (SelectedPed?.Drawables == null)
            {
                return null;
            }

            foreach (var drawable in SelectedPed.Drawables)
            {
                if (drawable?.Skeleton?.Bones?.Items != null)
                {
                    return drawable.Skeleton;
                }
            }

            return null;
        }

        private void RenderFloor()
        {
            if (Renderer.renderfloor)
            {
                if (floorVerticesDict.TryGetValue("DrawableFloor", out var floorVerticesList))
                {
                    if (Renderer.SelDrawable != null && Renderer.SelDrawable.IsHighHeelsEnabled)
                    {
                        List<VertexTypePC> newFloorVerticesList = new List<VertexTypePC>();

                        if (highheelvaluechanged || newFloorVerticesList.Count == 0)
                        {
                            newFloorVerticesList.Clear();

                            foreach (var ver in floorVerticesList)
                            {
                                var newPosition = new Vector3(ver.Position.X, ver.Position.Y, ver.Position.Z - Renderer.SelDrawable.HighHeelsValue);
                                newFloorVerticesList.Add(new VertexTypePC
                                {
                                    Position = newPosition,
                                    Colour = ver.Colour
                                });
                            }

                            highheelvaluechanged = false;
                        }

                        Renderer.RenderTriangles(newFloorVerticesList);
                    }
                    else
                    {
                        Renderer.RenderTriangles(floorVerticesList);
                    }
                }
            }

            if (floorCheckbox.Checked)
            {
                if (floorVerticesDict.TryGetValue("PreviewFloor", out var previewFloorVerticesList))
                {
                    List<VertexTypePC> newPreviewFloorVerticesList = new List<VertexTypePC>();
                    float floorUpDownValue = (float)floorUpDown.Value / 10;

                    foreach (var ver in previewFloorVerticesList)
                    {
                        var newPosition = new Vector3(ver.Position.X, ver.Position.Y, ver.Position.Z - floorUpDownValue);
                        newPreviewFloorVerticesList.Add(new VertexTypePC
                        {
                            Position = newPosition,
                            Colour = ver.Colour
                        });
                    }

                    Renderer.RenderTriangles(newPreviewFloorVerticesList);
                }
            }
        }

        public void BuffersResized(int w, int h)
        {
            Renderer.BuffersResized(w, h);
        }
        public bool ConfirmQuit()
        {
            return true;
        }

        private void Init()
        {
            //called from PedForm_Load

            if (!initedOk)
            {
                Close();
                return;
            }

            MouseWheel += PedsForm_MouseWheel;

  
            if (!GTAFolder.IsCurrentGTAFolderValid())
            {
                Close();
                return;
            }

            ShaderParamNames[] texsamplers = RenderableGeometry.GetTextureSamplerList();
            foreach (var texsampler in texsamplers)
            {
                TextureSamplerComboBox.Items.Add(texsampler);
            }

            Input.Init();

            Renderer.Start();

            LoadCustomAnimationsFromFolder();
        }

        private void ContentThread()
        {
            try
            {
                //main content loading thread.
                running = true;

                UpdateStatus(PvLang.T("Pv_Scanning"));

                try
                {
                    GTA5Keys.LoadFromPath(GTAFolder.CurrentGTAFolder, Settings.Default.Key);
                }
                catch
                {
                MessageBox.Show(PvLang.T("Pv_KeysNotFound"));
                    running = false;
                    return;
                }

                try
                {
                    GameFileCache.EnableDlc = false;
                    GameFileCache.EnableMods = false;
                    GameFileCache.LoadPeds = true;
                    GameFileCache.LoadVehicles = false;
                    GameFileCache.LoadAudio = false;
                    GameFileCache.LoadArchetypes = false;//to speed things up a little
                    GameFileCache.BuildExtendedJenkIndex = false;//to speed things up a little
                    GameFileCache.DoFullStringIndex = true;//to get all global text from DLC...
                    GameFileCache.Init(UpdateStatus, LogError);
                }
                catch (Exception ex)
                {
                    LogError("Failed to initialize game file cache: " + ex.Message);
                    LogError("GTA V installation may be corrupted or incomplete. 3D Preview disabled.");
                    UpdateStatus(PvLang.T("Pv_GtaFilesCorrupted"));
                    running = false;
                    return;
                }

                UpdateGlobalPedsUI();


                LoadWorld();
                isLoading = false;
                Task.Run(() => {
                    while (formopen && !IsDisposed) //renderer content loop
                    {
                        bool rcItemsPending = Renderer.ContentThreadProc();
                        if (!rcItemsPending)
                        {
                            Thread.Sleep(1); //sleep if there's nothing to do
                        }
                    }
                });

                while (formopen && !IsDisposed) //main asset loop
                {
                    bool fcItemsPending = GameFileCache.ContentThreadProc();
                    if (!fcItemsPending)
                    {
                        Thread.Sleep(1); //sleep if there's nothing to do
                    }
                }

                GameFileCache.Clear();
                running = false;
            }
            catch (Exception ex)
            {
                LogError("Unhandled exception in ContentThread: " + ex.Message);
                LogError("Stack trace: " + ex.StackTrace);
                running = false;
            }
        }

        private void LoadSettings()
        {
            var s = Settings.Default;
            WireframeCheckBox.Checked = false;
            HDRRenderingCheckBox.Checked = false;
            ShadowsCheckBox.Checked = true;

            EnableAnimationCheckBox.Checked = false;
            ClipComboBox.Enabled = false;
            ClipDictComboBox.Enabled = false;
            CustomAnimComboBox.Enabled = false;
            EnableRootMotionCheckBox.Enabled = false;
            PlaybackSpeedTrackBar.Enabled = false;

            RenderModeComboBox.SelectedIndex = Math.Max(RenderModeComboBox.FindString(s.RenderMode), 0);
            TextureSamplerComboBox.SelectedIndex = Math.Max(TextureSamplerComboBox.FindString(s.RenderTextureSampler), 0);
            TextureCoordsComboBox.SelectedIndex = Math.Max(TextureCoordsComboBox.FindString(s.RenderTextureSamplerCoord), 0);

            // Camera presets
            FillDataGridView();
            LoadLastUsedPreset();
        }
        private void LoadWorld()
        {
            try
            {
                UpdateStatus(PvLang.T("Pv_LoadingTimecycles"));
                timecycle.Init(GameFileCache, UpdateStatus);
                timecycle.SetTime(Renderer.timeofday);
            }
            catch (Exception ex)
            {
                UpdateStatus(PvLang.T("Pv_TimecycleFailed"));
                LogError($"Timecycle init error: {ex.Message}");
            }

            try
            {
                UpdateStatus(PvLang.T("Pv_LoadingMaterials"));
                BoundsMaterialTypes.Init(GameFileCache);
            }
            catch (Exception ex)
            {
                UpdateStatus(PvLang.T("Pv_MaterialsFailed"));
                LogError($"Materials init error: {ex.Message}");
            }

            try
            {
                UpdateStatus(PvLang.T("Pv_LoadingWeather"));
                weather.Init(GameFileCache, UpdateStatus, timecycle);
            }
            catch (Exception ex)
            {
                UpdateStatus(PvLang.T("Pv_WeatherFailed"));
                LogError($"Weather init error: {ex.Message}");
            }

            try
            {
                UpdateStatus(PvLang.T("Pv_LoadingClouds"));
                clouds.Init(GameFileCache, UpdateStatus, weather);
            }
            catch (Exception ex)
            {
                UpdateStatus(PvLang.T("Pv_CloudsWarning"));
                LogError($"Clouds init error: {ex.Message}");
            }

        }

        private void UpdateStatus(string text)
        {
            try
            {
                if (InvokeRequired)
                {
                    BeginInvoke(new Action(() => { UpdateStatus(text); }));
                }
                else
                {
                    StatusLabel.Text = text;
                }
            }
            catch { }
        }
        private void LogError(string text)
        {
            try
            {
                if (InvokeRequired)
                {
                    Invoke(new Action(() => { LogError(text); }));
                }
                else
                {
                    //TODO: error logging..
                    ConsoleTextBox.AppendText(text + "\r\n");
                    //StatusLabel.Text = text;
                    //MessageBox.Show(text);
                }
            }
            catch { }
        }

        private void UpdateMousePosition(MouseEventArgs e)
        {
            MouseX = e.X;
            MouseY = e.Y;
            MouseLastPoint = e.Location;
        }

        private void RotateCam(int dx, int dy)
        {
            camera.MouseRotate(dx, dy);
            ClearActivePreset();
        }

        private void MoveCameraToView(Vector3 pos, float rad)
        {
            //move the camera to a default place where the given sphere is fully visible.

            rad = Math.Max(0.01f, rad*0.1f);

            camera.FollowEntity.Position = pos;
            camera.TargetDistance = rad * 1.2f;
            camera.CurrentDistance = rad * 1.2f;

            camera.UpdateProj = true;

        }
        private void AddDrawableTreeNode(DrawableBase drawable, string name, bool check)
        {
            var tnode = TexturesTreeView.Nodes.Add(name);
            var dnode = ModelsTreeView.Nodes.Add(name);
            dnode.Tag = drawable;
            dnode.Checked = check;

            if (IsSelectedNodeName(name))
            {
                string drawableTypeName;
                string[] nameParts = name.Split(' ')[1].Trim('(', ')').Split('_');

                if (nameParts.Length <= 1 || nameParts[0] != "p")
                {
                    drawableTypeName = nameParts[0];
                    var sameName = ModelsTreeView.Nodes.Cast<TreeNode>().Where(n =>
                        n.Text.Contains(drawableTypeName) &&
                        !IsSelectedNodeName(n.Text) &&
                        !IsSavedNodeName(n.Text)
                    ).ToList();
                    if (sameName.Count > 0)
                    {
                        foreach (var node in sameName)
                        {
                            if (_hiddenComponentNodeNames.Contains(node.Text)) continue;
                            node.Checked = !node.Checked;
                        }
                    }
                }
            }

            AddDrawableModelsTreeNodes(drawable.DrawableModels?.High, PvLang.T("Pv_LodHigh"), true, dnode, tnode);
            AddDrawableModelsTreeNodes(drawable.DrawableModels?.Med, PvLang.T("Pv_LodMed"), false, dnode, tnode);
            AddDrawableModelsTreeNodes(drawable.DrawableModels?.Low, PvLang.T("Pv_LodLow"), false, dnode, tnode);
            AddDrawableModelsTreeNodes(drawable.DrawableModels?.VLow, PvLang.T("Pv_LodVLow"), false, dnode, tnode);

        }
        private void AddDrawableModelsTreeNodes(DrawableModel[] models, string prefix, bool check, TreeNode parentDrawableNode = null, TreeNode parentTextureNode = null)
        {
            if (models == null) return;

            for (int mi = 0; mi < models.Length; mi++)
            {
                var tnc = (parentDrawableNode != null) ? parentDrawableNode.Nodes : ModelsTreeView.Nodes;

                var model = models[mi];
                string mprefix = prefix + " " + (mi + 1).ToString();
                var mnode = tnc.Add(mprefix + " " + model.ToString());
                mnode.Tag = model;
                mnode.Checked = check;

                var ttnc = (parentTextureNode != null) ? parentTextureNode.Nodes : TexturesTreeView.Nodes;
                var tmnode = ttnc.Add(mprefix + " " + model.ToString());
                tmnode.Tag = model;

                if (!check)
                {
                    Renderer.SelectionModelDrawFlags[model] = false;
                }

                if (model.Geometries == null) continue;

                foreach (var geom in model.Geometries)
                {
                    var gname = geom.ToString();
                    var gnode = mnode.Nodes.Add(gname);
                    gnode.Tag = geom;
                    gnode.Checked = true;// check;

                    var tgnode = tmnode.Nodes.Add(gname);
                    tgnode.Tag = geom;

                    if ((geom.Shader != null) && (geom.Shader.ParametersList != null) && (geom.Shader.ParametersList.Hashes != null))
                    {
                        var pl = geom.Shader.ParametersList;
                        var h = pl.Hashes;
                        var p = pl.Parameters;
                        for (int ip = 0; ip < h.Length; ip++)
                        {
                            var hash = pl.Hashes[ip];
                            var parm = pl.Parameters[ip];
                            var tex = parm.Data as TextureBase;
                            if (tex != null)
                            {
                                var t = tex as Texture;
                                var tstr = tex.Name.Trim();
                                if (t != null)
                                {
                                    tstr = string.Format("{0} ({1}x{2}, embedded)", tex.Name, t.Width, t.Height);
                                }
                                var tnode = tgnode.Nodes.Add(hash.ToString().Trim() + ": " + tstr);
                                tnode.Tag = tex;
                            }
                        }
                        tgnode.Expand();
                    }

                }

                mnode.Expand();
                tmnode.Expand();
            }
        }
        private void UpdateSelectionDrawFlags(TreeNode node)
        {
            //update the selection draw flags depending on tag and checked/unchecked
            var drwbl = node.Tag as DrawableBase;
            var model = node.Tag as DrawableModel;
            var geom = node.Tag as DrawableGeometry;
            bool rem = node.Checked;
            lock (Renderer.RenderSyncRoot)
            {
                if (drwbl != null)
                {
                    if (rem)
                    {
                        if (Renderer.SelectionDrawableDrawFlags.ContainsKey(drwbl))
                        {
                            Renderer.SelectionDrawableDrawFlags.Remove(drwbl);
                        }
                    }
                    else
                    {
                        Renderer.SelectionDrawableDrawFlags[drwbl] = false;
                    }
                }
                if (model != null)
                {
                    if (rem)
                    {
                        if (Renderer.SelectionModelDrawFlags.ContainsKey(model))
                        {
                            Renderer.SelectionModelDrawFlags.Remove(model);
                        }
                    }
                    else
                    {
                        Renderer.SelectionModelDrawFlags[model] = false;
                    }
                }
                if (geom != null)
                {
                    if (rem)
                    {
                        if (Renderer.SelectionGeometryDrawFlags.ContainsKey(geom))
                        {
                            Renderer.SelectionGeometryDrawFlags.Remove(geom);
                        }
                    }
                    else
                    {
                        Renderer.SelectionGeometryDrawFlags[geom] = false;
                    }
                }
                //updateArchetypeStatus = true;
            }
        }

        private void UpdateGlobalPedsUI()
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => { UpdateGlobalPedsUI(); }));
            }
            else
            {

                var index = PedModel == "mp_f_freemode_01" ? 0 : 1;

                PedNameComboBox.Items.Add("mp_f_freemode_01");
                PedNameComboBox.Items.Add("mp_m_freemode_01");
                PedNameComboBox.SelectedIndex = index;
            }

        }

        private void UpdateModelsUI()
        {
            Renderer.SelectionDrawableDrawFlags.Clear();
            Renderer.SelectionModelDrawFlags.Clear();
            Renderer.SelectionGeometryDrawFlags.Clear();
            ModelsTreeView.Nodes.Clear();
            ModelsTreeView.ShowRootLines = true;
            TexturesTreeView.Nodes.Clear();
            TexturesTreeView.ShowRootLines = true;

            if (SelectedPed == null) return;

            // The following could be combined into a single for loop with a conditional check inside
            if (!renderOnlySelected)
            {
                for (int i = 0; i < 12; i++)
                {
                    var drawable = SelectedPed.Drawables[i];
                    var drawablename = SelectedPed.DrawableNames[i];

                    if (drawable != null)
                    {
                        AddDrawableTreeNode(drawable, drawablename, !_hiddenComponentNodeNames.Contains(drawablename));
                    }
                }
            }
            else
            {
                // Disabling rendering for all drawables.
                // Code below this for loop will override this flag for the drawable(s) we want to render.
                for (int i = 0; i < 12; i++)
                {
                    var drawable = SelectedPed.Drawables[i];

                    if (drawable != null)
                    {
                        Renderer.SelectionDrawableDrawFlags[drawable] = false;
                    }
                }
            }

            foreach (var drawable in LoadedDrawables.Values)
            {
                AddDrawableTreeNode(drawable, SelectedNodeName(drawable.Name), true);
            }

            if (SavedDrawables.Count > 0)
            {
                foreach (var drawable in SavedDrawables.Values)
                {
                    if (LoadedDrawables.Values.Contains(drawable)) continue;
                    AddDrawableTreeNode(drawable, SavedNodeName(drawable.Name), true);
                }
            }
        }

        public void LoadAnimsForModel(string pedname)
        {
            if(pedname == "mp_m_freemode_01")
            {
                ClipDictComboBox.Text = "move_m@generic";
            } 
            else if(pedname == "mp_f_freemode_01")
            {
                ClipDictComboBox.Text = "move_f@generic";
            }

            ClipComboBox.Text = "idle";
            LoadClipDict(ClipDictComboBox.Text);
            SelectClip("idle");
        }

        public void LoadPed(string pedname = "")
        {
            if (string.IsNullOrEmpty(pedname))
            {
                pedname = PedNameComboBox.Text;
            }
            PedNameComboBox.Text = pedname;

            var pedhash = JenkHash.GenHash(pedname.ToLowerInvariant());
            var pedchange = SelectedPed.NameHash != pedhash;

            SelectedPed.Init(pedname, GameFileCache);

            LoadModel(SelectedPed.Yft, pedchange);
            if(EnableAnimationCheckBox.Checked)
            {
                LoadAnimsForModel(pedname);
            }
            
            var vi = SelectedPed.Ymt?.VariationInfo;
            if (vi != null)
            {
                for (int i = 0; i < 12; i++)
                {
                    PopulateCompCombo(ComponentComboBoxes.ElementAt(i), vi.GetComponentData(i));
                }
            }

            head_updown.Maximum = ComponentComboBoxes[0].Count - 1;
            berd_updown.Maximum = ComponentComboBoxes[1].Count - 1;
            hair_updown.Maximum = ComponentComboBoxes[2].Count - 1;
            uppr_updown.Maximum = ComponentComboBoxes[3].Count - 1;
            lowr_updown.Maximum = ComponentComboBoxes[4].Count - 1;
            feet_updown.Maximum = ComponentComboBoxes[6].Count - 1;

            var index = PedNameComboBox.SelectedIndex;
            head_updown.Value = GetCompSettingsValue("HeadComp", index);
            berd_updown.Value = GetCompSettingsValue("BerdComp", index);
            hair_updown.Value = GetCompSettingsValue("HairComp", index);
            uppr_updown.Value = GetCompSettingsValue("UpprComp", index);
            lowr_updown.Value = GetCompSettingsValue("LowrComp", index);
            feet_updown.Value = GetCompSettingsValue("FeetComp", index);

            SetComponentDrawable(0, (int)head_updown.Value);
            SetComponentDrawable(1, (int)berd_updown.Value);
            SetComponentDrawable(2, (int)hair_updown.Value);
            SetComponentDrawable(3, (int)uppr_updown.Value);
            SetComponentDrawable(4, (int)lowr_updown.Value);
            SetComponentDrawable(6, (int)feet_updown.Value);


            UpdateModelsUI();
        }
       
        public int GetCompSettingsValue(string name, int index)
        {

            string[] settings = (Settings.Default[name] as string).Split(';');
            if (settings != null)
            {
                return Convert.ToInt32(settings[index]);
            }
                return 0;
            }

        public void UpdateSelectedDrawable(Drawable d, TextureDictionary t, Dictionary<string, string> updates)
        {
            Renderer.SelDrawable = d;
            Renderer.SelectedDrawableChanged = true;

            UpdatePolygonVertexCountLabels();

            foreach (var update in updates)
            {
                var value = update.Value.ToString().ToLower();
                switch (update.Key)
                {
                    case "EnableKeepPreview":
                        var v = bool.Parse(value);
                        //if loadeddrawables already contains drawable, remove it
                        if (v == true && !SavedDrawables.ContainsKey(d.Name))
                        {
                            SavedDrawables.Add(d.Name, d);
                            SavedTextures.Add(d, t);
                            UpdateModelsUI();
                        }
                        else if (v == false && SavedDrawables.ContainsKey(d.Name))
                        {
                            SavedDrawables.Remove(d.Name);
                            SavedTextures.Remove(d);
                            UpdateModelsUI();
                        }
                        break;
                    case "EnableHairScale":
                        Renderer.SelDrawable.IsHairScaleEnabled = bool.Parse(value);
                        break;
                    case "HairScaleValue":
                        Renderer.SelDrawable.HairScaleValue = Convert.ToSingle(value);
                        break;
                    case "EnableHighHeels":
                        Renderer.SelDrawable.IsHighHeelsEnabled = bool.Parse(value);
                        Renderer.renderfloor = Renderer.SelDrawable.IsHighHeelsEnabled;
                        break;
                    case "HighHeelsValue":
                        Renderer.SelDrawable.HighHeelsValue = Convert.ToSingle(value) / 10;
                        Renderer.renderfloor = Renderer.SelDrawable.IsHighHeelsEnabled;
                        highheelvaluechanged = true;
                        break;
                    case "GenderChanged":
                        LoadPed(PedModel);
                        break;
                    default:
                        break;
                }
            }
        }

        private void UpdatePolygonVertexCountLabels()
        {
            if (Renderer.SelDrawable != null)
            {
                int polycount = 0;
                int vertcount = 0;
                var highModels = Renderer.SelDrawable.DrawableModels?.High;
                if (highModels != null)
                {
                    foreach (var model in highModels)
                    {
                        if (model.Geometries != null)
                        {
                            foreach (var geom in model.Geometries)
                            {
                                polycount += (int)(geom.IndicesCount / 3);
                                vertcount += geom.VerticesCount;
                            }
                        }
                    }
                }
                PolygonCountText.Text = polycount.ToString();
                VertexCountText.Text = vertcount.ToString();
            }
            else
            {
                PolygonCountText.Text = "0";
                VertexCountText.Text = "0";
            }
        }

        public void LoadModel(YftFile yft, bool movecamera = true)
        {
            if (yft == null) return;

            //FileName = yft.Name;
            //Yft = yft;

            var dr = yft.Fragment?.Drawable;
            // Don't move camera if we have an active preset
            if (movecamera && (dr != null) && _activePresetName == null)
            {
                MoveCameraToView(dr.BoundingCenter, dr.BoundingSphereRadius);
            }

            //UpdateModelsUI(yft.Fragment.Drawable);
        }

        private void PopulateCompCombo(List<ComponentComboItem> c, MCPVComponentData compData)
        {
            if (compData?.DrawblData3 == null) return;
            foreach (var item in compData.DrawblData3)
            {
                c.Add(new ComponentComboItem(item));
            }
        }

        private void SetComponentDrawable(int compIndex, int itemIndex)
        {
            var s = ComponentComboBoxes[compIndex][itemIndex];

            SelectedPed.SetComponentDrawable(compIndex, s.DrawableName, s.TextureName, GameFileCache);

            UpdateModelsUI();
        }

        private void LoadClipDict(string name)
        {
            var ycdhash = JenkHash.GenHash(name.ToLowerInvariant());
            var ycd = GameFileCache.GetYcd(ycdhash);
            while ((ycd != null) && (!ycd.Loaded))
            {
                Thread.Sleep(1);//kinda hacky
                ycd = GameFileCache.GetYcd(ycdhash);
            }

            SelectedPed.Ycd = ycd;

            ClipComboBox.Items.Clear();
            ClipComboBox.Items.Add("");

            if (ycd?.ClipMapEntries == null)
            {
                ClipComboBox.SelectedIndex = 0;
                SelectedPed.AnimClip = null;
                return;
            }

            List<string> items = new List<string>();
            foreach (var cme in ycd.ClipMapEntries)
            {
                if (cme.Clip != null)
                {
                    items.Add(cme.Clip.ShortName);
                }
            }

            items.Sort();
            foreach (var item in items)
            {
                ClipComboBox.Items.Add(item);
            }
        }

        private void SelectClip(string name)
        {
            MetaHash cliphash = JenkHash.GenHash(name);
            ClipMapEntry cme = null;
            SelectedPed.Ycd?.ClipMap?.TryGetValue(cliphash, out cme);
            SelectedPed.AnimClip = cme;

            PlaybackSpeedTrackBar.Value = 60;
            UpdatePlaybackSpeedLabel();
        }
        private void UpdateTimeOfDayLabel()
        {
            int v = TimeOfDayTrackBar.Value;
            float fh = v / 60.0f;
            int ih = (int)fh;
            int im = v - (ih * 60);
            if (ih == 24) ih = 0;
            TimeOfDayLabel.Text = string.Format("{0:00}:{1:00}", ih, im);
        }

        private void UpdateControlInputs(float elapsed)
        {
            if (elapsed > 0.1f) elapsed = 0.1f;

            var s = Settings.Default;

            float moveSpeed = 2.0f;


            Input.Update();

            if (Input.ShiftPressed)
            {
                moveSpeed *= 5.0f;
            }
            if (Input.CtrlPressed)
            {
                moveSpeed *= 0.2f;
            }

            Vector3 movevec = Input.KeyboardMoveVec(false);

            if (Input.xbenable)
            {
                movevec.X += Input.xblx;
                movevec.Z -= Input.xbly;
                moveSpeed *= (1.0f + (Math.Min(Math.Max(Input.xblt, 0.0f), 1.0f) * 15.0f)); //boost with left trigger
                if (Input.ControllerButtonPressed(GamepadButtonFlags.A | GamepadButtonFlags.RightShoulder | GamepadButtonFlags.LeftShoulder))
                {
                    moveSpeed *= 5.0f;
                }
            }
            {
                //normal movement
                movevec *= elapsed * moveSpeed * Math.Min(camera.TargetDistance, 50.0f);
            }


            Vector3 movewvec = camera.ViewInvQuaternion.Multiply(movevec);
            camEntity.Position += movewvec;

            if (Input.xbenable)
            {
                camera.ControllerRotate(Input.xbrx, Input.xbry, elapsed);

                float zoom = 0.0f;
                float zoomspd = s.XInputZoomSpeed;
                float zoomamt = zoomspd * elapsed;
                if (Input.ControllerButtonPressed(GamepadButtonFlags.DPadUp)) zoom += zoomamt;
                if (Input.ControllerButtonPressed(GamepadButtonFlags.DPadDown)) zoom -= zoomamt;

                camera.ControllerZoom(zoom);
            }
        }

        private void PedsForm_Load(object sender, EventArgs e)
        {
            Init();
        }

        private void PedsForm_MouseDown(object sender, MouseEventArgs e)
        {
            switch (e.Button)
            {
                case MouseButtons.Left: MouseLButtonDown = true; break;
                case MouseButtons.Right: MouseRButtonDown = true; break;
            }

            if (!ToolsPanelShowButton.Focused)
            {
                ToolsPanelShowButton.Focus(); //make sure no textboxes etc are focused!
            }

            MouseDownPoint = e.Location;
            MouseLastPoint = MouseDownPoint;

            if (MouseLButtonDown)
            {
            }

            if (MouseRButtonDown)
            {
                //SelectMousedItem();
            }

            MouseX = e.X; //to stop jumps happening on mousedown, sometimes the last MouseMove event was somewhere else... (eg after clicked a menu)
            MouseY = e.Y;
        }

        private void PedsForm_MouseUp(object sender, MouseEventArgs e)
        {
            switch (e.Button)
            {
                case MouseButtons.Left: MouseLButtonDown = false; break;
                case MouseButtons.Right: MouseRButtonDown = false; break;
            }

        }

        private void PedsForm_MouseMove(object sender, MouseEventArgs e)
        {
            int dx = e.X - MouseX;
            int dy = e.Y - MouseY;

            {
                if (MouseLButtonDown)
                {
                    RotateCam(dx, dy);
                }
                if (MouseRButtonDown)
                {
                    if (Renderer.controllightdir)
                    {
                        Renderer.lightdirx += (dx * camera.Sensitivity);
                        Renderer.lightdiry += (dy * camera.Sensitivity);
                    }
                    else if (Renderer.controltimeofday)
                    {
                        float tod = Renderer.timeofday;
                        tod += (dx - dy) / 30.0f;
                        while (tod >= 24.0f) tod -= 24.0f;
                        while (tod < 0.0f) tod += 24.0f;
                        timecycle.SetTime(tod);
                        Renderer.timeofday = tod;

                        float fv = tod * 60.0f;
                        TimeOfDayTrackBar.Value = (int)fv;
                        UpdateTimeOfDayLabel();
                    }
                }

                UpdateMousePosition(e);
            }
        }

        private void PedsForm_MouseWheel(object sender, MouseEventArgs e)
        {
            if (e.Delta != 0)
            {
                camera.MouseZoom(e.Delta);
                ClearActivePreset();
            }
        }

        private void PedsForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (ActiveControl is TextBox)
            {
                var tb = ActiveControl as TextBox;
                if (!tb.ReadOnly) return; //don't move the camera when typing!
            }
            if (ActiveControl is ComboBox)
            {
                var cb = ActiveControl as ComboBox;
                if (cb.DropDownStyle != ComboBoxStyle.DropDownList) return; //nontypable combobox
            }

            bool enablemove = true;// (!iseditmode) || (MouseLButtonDown && (GrabbedMarker == null) && (GrabbedWidget == null));

            Input.KeyDown(e, enablemove);

            var k = e.KeyCode;
            var kb = Input.keyBindings;
            bool ctrl = Input.CtrlPressed;
            bool shift = Input.ShiftPressed;


            if (!ctrl)
            {
                if (k == kb.MoveSlowerZoomIn)
                {
                    camera.MouseZoom(1);
                }
                if (k == kb.MoveFasterZoomOut)
                {
                    camera.MouseZoom(-1);
                }
            }
        }

        private void PedsForm_KeyUp(object sender, KeyEventArgs e)
        {
            Input.KeyUp(e);

            if (ActiveControl is TextBox)
            {
                var tb = ActiveControl as TextBox;
                if (!tb.ReadOnly) return; //don't move the camera when typing!
            }
            if (ActiveControl is ComboBox)
            {
                var cb = ActiveControl as ComboBox;
                if (cb.DropDownStyle != ComboBoxStyle.DropDownList) return; //non-typable combobox
            }
        }

        private void PedsForm_Deactivate(object sender, EventArgs e)
        {
            //try not to lock keyboard movement if the form loses focus.
            Input.KeyboardStop();
        }

        private void StatsUpdateTimer_Tick(object sender, EventArgs e)
        {
            StatsLabel.Text = Renderer.GetStatusText();

            if (Renderer.timerunning)
            {
                float fv = Renderer.timeofday * 60.0f;
                //TimeOfDayTrackBar.Value = (int)fv;
                UpdateTimeOfDayLabel();
            }
        }

        private void ToolsPanelShowButton_Click(object sender, EventArgs e)
        {
            ToolsPanel.Visible = true;
        }

        private void ToolsPanelHideButton_Click(object sender, EventArgs e)
        {
            ToolsPanel.Visible = false;
        }

        private void ToolsDragPanel_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                toolsPanelResizing = true;
                toolsPanelResizeStartX = e.X + ToolsPanel.Left + ToolsDragPanel.Left;
                toolsPanelResizeStartLeft = ToolsPanel.Left;
                toolsPanelResizeStartRight = ToolsPanel.Right;
            }
        }

        private void ToolsDragPanel_MouseUp(object sender, MouseEventArgs e)
        {
            toolsPanelResizing = false;
        }

        private void ToolsDragPanel_MouseMove(object sender, MouseEventArgs e)
        {
            if (toolsPanelResizing)
            {
                int rx = e.X + ToolsPanel.Left + ToolsDragPanel.Left;
                int dx = rx - toolsPanelResizeStartX;
                ToolsPanel.Width = toolsPanelResizeStartRight - toolsPanelResizeStartLeft + dx;
            }
        }

        private void ModelsTreeView_AfterCheck(object sender, TreeViewEventArgs e)
        {
            if (e.Node != null)
            {
                UpdatePersistedComponentVisibility(e.Node, e.Action);
                UpdateSelectionDrawFlags(e.Node);
            }
        }

        private bool IsPersistableComponentNode(TreeNode node)
        {
            return (node?.Parent == null) &&
                   !IsSelectedNodeName(node.Text) &&
                   !IsSavedNodeName(node.Text);
        }

        private void UpdatePersistedComponentVisibility(TreeNode node, TreeViewAction action)
        {
            if (!IsPersistableComponentNode(node)) return;
            if ((action != TreeViewAction.ByMouse) && (action != TreeViewAction.ByKeyboard)) return;

            if (node.Checked)
            {
                _hiddenComponentNodeNames.Remove(node.Text);
            }
            else
            {
                _hiddenComponentNodeNames.Add(node.Text);
            }
        }

        private void ModelsTreeView_NodeMouseDoubleClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Node != null)
            {
                e.Node.Checked = !e.Node.Checked;
                UpdatePersistedComponentVisibility(e.Node, TreeViewAction.ByMouse);
                //UpdateSelectionDrawFlags(e.Node);
            }
        }

        private void ModelsTreeView_KeyPress(object sender, KeyPressEventArgs e)
        {
            e.Handled = true; //stops annoying ding sound...
        }

        private void ShadowsCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            lock (Renderer.RenderSyncRoot)
            {
                Renderer.shaders.shadows = ShadowsCheckBox.Checked;
            }
        }

        private void ControlLightDirCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            Renderer.controllightdir = ControlLightDirCheckBox.Checked;
        }

        private void TimeOfDayTrackBar_Scroll(object sender, EventArgs e)
        {
            int v = TimeOfDayTrackBar.Value;
            float fh = v / 60.0f;
            UpdateTimeOfDayLabel();
            lock (Renderer.RenderSyncRoot)
            {
                Renderer.timeofday = fh;
                timecycle.SetTime(Renderer.timeofday);
            }
        }

        private void WireframeCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            Renderer.shaders.wireframe = WireframeCheckBox.Checked;
        }

        private void RenderModeComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            TextureSamplerComboBox.Enabled = false;
            TextureCoordsComboBox.Enabled = false;
            switch (RenderModeComboBox.Text)
            {
                default:
                case "Default":
                    Renderer.shaders.RenderMode = WorldRenderMode.Default;
                    break;
                case "Single texture":
                    Renderer.shaders.RenderMode = WorldRenderMode.SingleTexture;
                    TextureSamplerComboBox.Enabled = true;
                    TextureCoordsComboBox.Enabled = true;
                    break;
                case "Vertex normals":
                    Renderer.shaders.RenderMode = WorldRenderMode.VertexNormals;
                    break;
                case "Vertex tangents":
                    Renderer.shaders.RenderMode = WorldRenderMode.VertexTangents;
                    break;
                case "Vertex colour 1":
                    Renderer.shaders.RenderMode = WorldRenderMode.VertexColour;
                    Renderer.shaders.RenderVertexColourIndex = 1;
                    break;
                case "Vertex colour 2":
                    Renderer.shaders.RenderMode = WorldRenderMode.VertexColour;
                    Renderer.shaders.RenderVertexColourIndex = 2;
                    break;
                case "Vertex colour 3":
                    Renderer.shaders.RenderMode = WorldRenderMode.VertexColour;
                    Renderer.shaders.RenderVertexColourIndex = 3;
                    break;
                case "Texture coord 1":
                    Renderer.shaders.RenderMode = WorldRenderMode.TextureCoord;
                    Renderer.shaders.RenderTextureCoordIndex = 1;
                    break;
                case "Texture coord 2":
                    Renderer.shaders.RenderMode = WorldRenderMode.TextureCoord;
                    Renderer.shaders.RenderTextureCoordIndex = 2;
                    break;
                case "Texture coord 3":
                    Renderer.shaders.RenderMode = WorldRenderMode.TextureCoord;
                    Renderer.shaders.RenderTextureCoordIndex = 3;
                    break;
            }
        }

        private void TextureSamplerComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (TextureSamplerComboBox.SelectedItem is ShaderParamNames)
            {
                Renderer.shaders.RenderTextureSampler = (ShaderParamNames)TextureSamplerComboBox.SelectedItem;
            }
        }

        private void TextureCoordsComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            switch (TextureCoordsComboBox.Text)
            {
                default:
                case "Texture coord 1":
                    Renderer.shaders.RenderTextureSamplerCoord = 1;
                    break;
                case "Texture coord 2":
                    Renderer.shaders.RenderTextureSamplerCoord = 2;
                    break;
                case "Texture coord 3":
                    Renderer.shaders.RenderTextureSamplerCoord = 3;
                    break;
            }
        }

        private void SkeletonsCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            Renderer.renderskeletons = SkeletonsCheckBox.Checked;
        }

        private void StatusBarCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            StatusStrip.Visible = StatusBarCheckBox.Checked;
        }

        private void ErrorConsoleCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            ConsolePanel.Visible = ErrorConsoleCheckBox.Checked;
        }

        private void PedNameComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!GameFileCache.IsInited) return;

            LoadPed();
        }

        private void ClipDictComboBox_TextChanged(object sender, EventArgs e)
        {
            if (_suppressClipDictEvent) return;

            LoadClipDict(ClipDictComboBox.Text);
        }


        private void ClipComboBox_TextChanged(object sender, EventArgs e)
        {
            SelectClip(ClipComboBox.Text);
        }

        private void EnableRootMotionCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            SelectedPed.EnableRootMotion = EnableRootMotionCheckBox.Checked;
        }

        private void HDRRenderingCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            lock (Renderer.RenderSyncRoot)
            {
                Renderer.shaders.hdr = HDRRenderingCheckBox.Checked;
            }
        }

        private void EnableAnimationCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            ClipComboBox.Enabled = EnableAnimationCheckBox.Checked;
            ClipDictComboBox.Enabled = EnableAnimationCheckBox.Checked;
            CustomAnimComboBox.Enabled = EnableAnimationCheckBox.Checked;
            EnableRootMotionCheckBox.Enabled = EnableAnimationCheckBox.Checked;
            PlaybackSpeedTrackBar.Enabled = EnableAnimationCheckBox.Checked;

            if (EnableAnimationCheckBox.Checked)
            {
                LoadPed(PedNameComboBox.Text); //hacky reload ped to make it work
                LoadAnimsForModel(SelectedPed.Name);
            } 
            else
            {
                ClipDictComboBox.Text = "";
                ClipComboBox.Text = "";
                CustomAnimComboBox.Text = "";
            }
        }

        private void PlaybackSpeedTrackBar_Scroll(object sender, EventArgs e)
        {
            int v = PlaybackSpeedTrackBar.Value;
            float fh = v / 60.0f;
            UpdatePlaybackSpeedLabel();

            lock (Renderer.RenderSyncRoot)
            {
                SelectedPed.AnimClip.PlaybackSpeed = fh;
            }
        }

        private void UpdatePlaybackSpeedLabel()
        {
            int v = PlaybackSpeedTrackBar.Value;
            float fh = v / 60.0f;
            PlaybackSpeedLabel.Text = string.Format("{0:0.00}", fh);
        }

        private void OptionsComponent_UpDown_ValueChanged(object sender, EventArgs e)
        {
            var compId = Convert.ToInt32(((NumericUpDown)sender).Tag);
            var value = Convert.ToInt32(((NumericUpDown)sender).Value);

            SetComponentDrawable(compId, value);
        }

        private void Save_defaultComp_Click(object sender, EventArgs e)
        {
            //ugly as shit but yeah it works

            int index = PedNameComboBox.SelectedIndex;

            var head = Settings.Default.HeadComp.Split(';');
            head[index] = head_updown.Value.ToString();
            Settings.Default.HeadComp = string.Join(";", head);

            var berd = Settings.Default.BerdComp.Split(';');
            berd[index] = berd_updown.Value.ToString();
            Settings.Default.BerdComp = string.Join(";", berd);

            var hair = Settings.Default.HairComp.Split(';');
            hair[index] = hair_updown.Value.ToString();
            Settings.Default.HairComp = string.Join(";", hair);

            var uppr = Settings.Default.UpprComp.Split(';');
            uppr[index] = uppr_updown.Value.ToString();
            Settings.Default.UpprComp = string.Join(";", uppr);

            var lowr = Settings.Default.LowrComp.Split(';');
            lowr[index] = lowr_updown.Value.ToString();
            Settings.Default.LowrComp = string.Join(";", lowr);

            var feet = Settings.Default.FeetComp.Split(';');
            feet[index] = feet_updown.Value.ToString();
            Settings.Default.FeetComp = string.Join(";", feet);



            Settings.Default.Save();
        }

        private void LiveTexturePreview_Click(object sender, EventArgs e)
        {
            if (liveTexturePath != null)
            {
                liveTexturePath = null;
                Renderer.LiveTextureEnabled = false;
            }
            else
            {
                using (var fbd = new FolderBrowserDialog())
                {
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        liveTexturePath = fbd.SelectedPath;
                        Renderer.LiveTextureEnabled = true;
                    }
                }
            }

            liveTxtButton.Text = Renderer.LiveTextureEnabled ? PvLang.T("Pv_Disable") : PvLang.T("Pv_Enable");
            diffuseRadio.Enabled = !Renderer.LiveTextureEnabled;
            normalRadio.Enabled = !Renderer.LiveTextureEnabled;
            specularRadio.Enabled = !Renderer.LiveTextureEnabled;
        }

        private void liveTexture_CheckedChanged(object sender, EventArgs e)
        {
            RadioButton radioButton = sender as RadioButton;
            if (radioButton.Checked == true)
            {
                //compare control references, not Text - the text is localized
                if (radioButton == diffuseRadio)
                    Renderer.LiveTextureSelectedMode = LiveTextureMode.Diffuse;
                else if (radioButton == normalRadio)
                    Renderer.LiveTextureSelectedMode = LiveTextureMode.Normal;
                else if (radioButton == specularRadio)
                    Renderer.LiveTextureSelectedMode = LiveTextureMode.Specular;
            }
        }

        private void FloorCheckbox_CheckedChanged(object sender, EventArgs e)
        {
            floorUpDown.Enabled = floorCheckbox.Checked;
        }

        private void FloorUpDown_ValueChanged(object sender, EventArgs e)
        {
            var value = Convert.ToInt32(((NumericUpDown)sender).Value);

        }

        private void AutoRotateTimer_Tick(object sender, EventArgs e)
        {
            if (SelectedPed != null)
            {
                autoRotateAngle += AutoRotateSpeed * (float)Math.PI / 180f;
                if (autoRotateAngle > 2 * Math.PI) // Keep the autoRotateAngle within the 0 to 360
                {
                    autoRotateAngle -= 2 * (float)Math.PI;
                }

                Quaternion newRotation = Quaternion.RotationYawPitchRoll(0, 0, autoRotateAngle);
                SelectedPed.Rotation = newRotation;
                SelectedPed.UpdateEntity();
            }
        }

        private void AutoRotatePedCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (AutoRotatePedCheckBox.Checked)
            {
                autoRotateTimer.Start();
            }
            else
            {
                autoRotateTimer.Stop();
            }
        }

        private void OnlySelectedCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (OnlySelectedCheckBox.Checked == renderOnlySelected) { return; }
            renderOnlySelected = OnlySelectedCheckBox.Checked;
            
            UpdateModelsUI();
        }

        private void SetDefaultCameraPosition()
        {
            camera.FollowEntity = camEntity;
            camera.FollowEntity.Position = Vector3.Zero;// prevworldpos;

            // used to be Vector3.ForwardLH, but default animations rotates ped, so changed it to Vector3.ForwardRH 
            camera.FollowEntity.Orientation = Quaternion.LookAtLH(Vector3.Zero, Vector3.Up, Vector3.ForwardRH); 

            camera.TargetDistance = 2.0f;
            camera.CurrentDistance = 2.0f;
            camera.TargetRotation.Y = 0.2f;
            camera.CurrentRotation.Y = 0.2f;
            camera.TargetRotation.X = 1.0f * (float)Math.PI;
            camera.CurrentRotation.X = 1.0f * (float)Math.PI;

            if (SelectedPed != null)
            {
                // restart rotation angle, so ped faces camera
                autoRotateAngle = 0f;
                SelectedPed.Rotation = Quaternion.Identity;
                SelectedPed.UpdateEntity();
            }
        }

        private void LoadCustomAnimationsFromFolder()
        {
            try
            {
                string exeDirectory = AppDomain.CurrentDomain.BaseDirectory;
                string animationsFolder = Path.Combine(exeDirectory, "animations");

                if (!Directory.Exists(animationsFolder))
                    return;

                string[] files = Directory.GetFiles(animationsFolder, "*.ycd", SearchOption.TopDirectoryOnly);

                foreach (string filePath in files)
                {
                    string fileName = Path.GetFileName(filePath);

                    if (CustomAnimations.ContainsKey(fileName))
                        continue;

                    try
                    {
                        byte[] data = File.ReadAllBytes(filePath);

                        RpfResourceFileEntry resentry = RpfFile.CreateResourceFileEntry(ref data, 46);
                        byte[] decompressedData = ResourceBuilder.Decompress(data);

                        YcdFile ycd = new YcdFile();
                        ycd.Load(decompressedData, resentry);

                        if (ycd.ClipDictionary != null && ycd.ClipMapEntries != null && ycd.ClipMapEntries.Length > 0)
                        {
                            ycd.Loaded = true;
                            CustomAnimations[fileName] = ycd;
                            CustomAnimationPaths.Add(filePath);

                            CustomAnimComboBox.Items.Add(fileName);
                        }
                        else
                        {
                            Debug.WriteLine($"Skipping invalid custom animation: {fileName}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Error loading custom animation {fileName}: {ex.Message}");
                    }
                }

                CustomAnimComboBox.Refresh();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LoadCustomAnimationsFromFolder() failed: {ex.Message}");
            }
        }


        private string CopyAnimationToFolder(string sourceFilePath)
        {
            try
            {
                string exeDirectory = AppDomain.CurrentDomain.BaseDirectory;
                string animationsFolder = Path.Combine(exeDirectory, "animations");

                if (!Directory.Exists(animationsFolder))
                {
                    Directory.CreateDirectory(animationsFolder);
                }

                string fileName = Path.GetFileName(sourceFilePath);
                string destinationPath = Path.Combine(animationsFolder, fileName);

                File.Copy(sourceFilePath, destinationPath, true);

                return destinationPath;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error copying animation file:\n{ex.Message}",
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return sourceFilePath;
            }
        }

        private void UpdateCameraInputsText()
        {
            if (CameraPositionTextBox.Focused || CameraRotationTextBox.Focused || CameraDistanceTextBox.Focused)
                return;

            CameraPositionTextBox.Text = Vector3ToText(camEntity.Position);
            CameraRotationTextBox.Text = Vector3ToText(RadiansToDegrees(camera.CurrentRotation));
            CameraDistanceTextBox.Text = $"{camera.CurrentDistance.ToString("F4", CultureInfo.InvariantCulture)}";
        }

        private void UpdateCameraInputs()
        {
            if (_inputsUpdatePending) return;

            if (CameraPositionTextBox.InvokeRequired)
            {
                _inputsUpdatePending = true;

                BeginInvoke((Action)(() =>
                {
                    try
                    {
                        UpdateCameraInputsText();
                    }
                    finally
                    {
                        _inputsUpdatePending = false;
                    }
                }));
            }
            else
            {
                UpdateCameraInputsText();
            }
        }

        private string Vector3ToText(Vector3 v)
        {
            return $"{v.X.ToString("F4", CultureInfo.InvariantCulture)}, {v.Y.ToString("F4", CultureInfo.InvariantCulture)}, {v.Z.ToString("F4", CultureInfo.InvariantCulture)}";
        }

        private bool TryParseVector3FromText(string text, out Vector3 result)
        {
            result = Vector3.Zero;

            if (string.IsNullOrWhiteSpace(text))
                return false;

            var parts = text.Split(',');

            if (parts.Length != 3)
                return false;

            float x, y, z;

            if (!float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return false;
            if (!float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return false;
            if (!float.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out z)) return false;

            result = new Vector3(x, y, z);
            return true;
        }

        private static Vector3 DegreesToRadians(Vector3 degrees)
        {
            float radiansX = 3.14f * degrees.X / 180f;
            float radiansY = 3.14f * degrees.Y / 180f;
            float radiansZ = 3.14f * degrees.Z / 180f;

            return new Vector3(radiansX, radiansY, radiansZ);
        }

        private static Vector3 RadiansToDegrees(Vector3 radians)
        {
            float degreesX = radians.X * 180f / 3.14f;
            float degreesY = radians.Y * 180f / 3.14f;
            float degreesZ = radians.Z * 180f / 3.14f;

            return new Vector3(degreesX, degreesY, degreesZ);
        }

        private void CameraPositionTextBox_TextChanged(object sender, EventArgs e)
        {
            if (TryParseVector3FromText(CameraPositionTextBox.Text, out Vector3 position))
            {
                camEntity.Position = position;
                if (CameraPositionTextBox.Focused)
                {
                    ClearActivePreset();
                }
            }
        }

        private void CameraRotationTextBox_TextChanged(object sender, EventArgs e)
        {
            if (TryParseVector3FromText(CameraRotationTextBox.Text, out Vector3 rotationDeg))
            {
                var rotationRad = DegreesToRadians(rotationDeg);
                camera.CurrentRotation = rotationRad;
                camera.TargetRotation = rotationRad;
                if (CameraRotationTextBox.Focused)
                {
                    ClearActivePreset();
                }
            }
        }

        private void CameraDistanceTextBox_TextChanged(object sender, EventArgs e)
        {
            if (float.TryParse(CameraDistanceTextBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float distance))
            {
                camera.CurrentDistance = distance;
                camera.TargetDistance = distance;
                if (CameraDistanceTextBox.Focused)
                {
                    ClearActivePreset();
                }
            }
        }

        private void FillDataGridView()
        {
            CameraPresetsDataGridView.Rows.Clear();

            var presets = CameraPresetCollection.Deserialize(Settings.Default.CameraPresets);
            foreach (var mapValue in presets.Values)
            {
                DataGridViewRow NewPresetRow = new DataGridViewRow();

                NewPresetRow.CreateCells(CameraPresetsDataGridView);
                NewPresetRow.Cells[0].Value = mapValue.Name;
                NewPresetRow.Cells[1].Value = "✕";

                // Highlight active preset with green
                if (mapValue.Name == _activePresetName)
                {
                    NewPresetRow.DefaultCellStyle.BackColor = System.Drawing.Color.LightGreen;
                    NewPresetRow.DefaultCellStyle.ForeColor = System.Drawing.Color.Black;
                    NewPresetRow.DefaultCellStyle.SelectionBackColor = System.Drawing.Color.LightGreen;
                    NewPresetRow.DefaultCellStyle.SelectionForeColor = System.Drawing.Color.Black;
                }
                else
                {
                    NewPresetRow.DefaultCellStyle.SelectionBackColor = CameraPresetsDataGridView.DefaultCellStyle.BackColor;
                    NewPresetRow.DefaultCellStyle.SelectionForeColor = CameraPresetsDataGridView.DefaultCellStyle.ForeColor;
                }

                CameraPresetsDataGridView.Rows.Add(NewPresetRow);
            }
        }

        private void btn_addCameraPreset_Click(object sender, EventArgs e)
        {
            if (CameraSavePresetTextBox.Text.Length == 0)
                return;

            var presetName = CameraSavePresetTextBox.Text;

            var presets = CameraPresetCollection.Deserialize(Settings.Default.CameraPresets);
            var position = CameraPositionTextBox.Text;
            var rotation = CameraRotationTextBox.Text;
            var distance = CameraDistanceTextBox.Text;
            presets.Add(new CameraPreset(presetName, position, rotation, distance));
            Settings.Default.CameraPresets = presets.Serialize();
            Settings.Default.Save();

            CameraSavePresetTextBox.Text = "";
            SetActivePreset(presetName);
        }

        private void CameraPresetsDataGridView_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;

            var presets = CameraPresetCollection.Deserialize(Settings.Default.CameraPresets);
            if (e.RowIndex >= presets.Values.Count) return;

            // Delete preset (X column)
            if (e.ColumnIndex == CameraPresetsDataGridView.Columns["DataGridViewDelete"].Index)
            {
                var preset = presets.GetByIndex(e.RowIndex);
                var presetName = preset.Name;

                presets.RemoveByName(presetName);
                Settings.Default.CameraPresets = presets.Serialize();
                Settings.Default.Save();

                if (_activePresetName == presetName)
                {
                    ClearActivePreset();
                }

                FillDataGridView();
            }
        }

        private void CameraPresetsDataGridView_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            if (e.ColumnIndex != CameraPresetsDataGridView.Columns["DataGridViewName"].Index)
                return;

            var presets = CameraPresetCollection.Deserialize(Settings.Default.CameraPresets);
            if (e.RowIndex >= presets.Values.Count) return;

            var preset = presets.GetByIndex(e.RowIndex);

            ApplyCameraPreset(preset);
            SetActivePreset(preset.Name);
        }

        private void RestartCamera_Click(object sender, EventArgs e)
        {
            SetDefaultCameraPosition();
            ClearActivePreset();
        }

        private void SetActivePreset(string presetName)
        {
            _activePresetName = presetName;
            Settings.Default.LastUsedCameraPreset = presetName;
            Settings.Default.Save();
            FillDataGridView();
        }

        private void ClearActivePreset()
        {
            if (_activePresetName != null)
            {
                _activePresetName = null;
                FillDataGridView();
            }
        }

        private void LoadLastUsedPreset()
        {
            var lastUsedPresetName = Settings.Default.LastUsedCameraPreset;
            if (string.IsNullOrEmpty(lastUsedPresetName))
                return;

            var presets = CameraPresetCollection.Deserialize(Settings.Default.CameraPresets);
            var preset = presets.GetByName(lastUsedPresetName);

            if (preset != null)
            {
                _activePresetName = preset.Name;
                ApplyCameraPreset(preset);
                FillDataGridView();
            }
        }

        private void ApplyCameraPreset(CameraPreset preset)
        {
            if (TryParseVector3FromText(preset.Position, out Vector3 position))
            {
                camEntity.Position = position;
            }

            if (TryParseVector3FromText(preset.Rotation, out Vector3 rotationDeg))
            {
                var rotationRad = DegreesToRadians(rotationDeg);
                camera.CurrentRotation = rotationRad;
                camera.TargetRotation = rotationRad;
            }

            if (float.TryParse(preset.Distance, NumberStyles.Float, CultureInfo.InvariantCulture, out float distance))
            {
                camera.CurrentDistance = distance;
                camera.TargetDistance = distance;
            }

            CameraPositionTextBox.Text = preset.Position;
            CameraRotationTextBox.Text = preset.Rotation;
            CameraDistanceTextBox.Text = preset.Distance;
        }

        private void AddCustomAnimButton_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "YCD Files (*.ycd)|*.ycd|All Files (*.*)|*.*";
                ofd.Title = "Select Animation File";
                ofd.Multiselect = true;

                if (ofd.ShowDialog() != DialogResult.OK)
                    return;

                foreach (string filePath in ofd.FileNames)
                {
                    string fileName = Path.GetFileName(filePath);

                    if (CustomAnimations.ContainsKey(fileName))
                    {
                        UpdateStatus(PvLang.T("Pv_AnimAlreadyLoaded", fileName));
                        continue;
                    }

                    try
                    {
                        string copiedPath = CopyAnimationToFolder(filePath);

                        byte[] data = File.ReadAllBytes(copiedPath);
                        RpfResourceFileEntry resentry = RpfFile.CreateResourceFileEntry(ref data, 46);
                        byte[] decompressedData = ResourceBuilder.Decompress(data);

                        YcdFile ycd = new YcdFile();
                        ycd.Load(decompressedData, resentry);

                        if (ycd.ClipDictionary != null && ycd.ClipMapEntries != null && ycd.ClipMapEntries.Length > 0)
                        {
                            ycd.Loaded = true;
                            CustomAnimationPaths.Add(copiedPath);
                            CustomAnimations[fileName] = ycd;

                            CustomAnimComboBox.Items.Add(fileName);
                            CustomAnimComboBox.Refresh();

                            UpdateStatus(PvLang.T("Pv_AnimLoaded", fileName, ycd.ClipMapEntries.Length));
                        }
                        else
                        {
                            MessageBox.Show(PvLang.T("Pv_InvalidAnimFile", fileName), PvLang.T("Pv_Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(PvLang.T("Pv_FileLoadError", fileName, ex.Message),
                            PvLang.T("Pv_Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }


        private void CustomAnimComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (CustomAnimComboBox.SelectedIndex < 0)
                return;

            string selectedFileName = CustomAnimComboBox.SelectedItem.ToString();

            if (!CustomAnimations.TryGetValue(selectedFileName, out YcdFile ycd))
                return;

            SelectedPed.Ycd = ycd;

            ClipComboBox.Items.Clear();
            ClipComboBox.Items.Add("");

            if (ycd?.ClipMapEntries != null)
            {
                List<string> items = new List<string>();

                foreach (var cme in ycd.ClipMapEntries)
                {
                    if (cme.Clip != null)
                        items.Add(cme.Clip.ShortName);
                }

                items.Sort();
                foreach (var item in items)
                    ClipComboBox.Items.Add(item);
            }

            _suppressClipDictEvent = true;
            try
            {
                ClipDictComboBox.Text = "";
            }
            finally
            {
                _suppressClipDictEvent = false;
            }

            if (ClipComboBox.Items.Count > 1)
            {
                ClipComboBox.SelectedIndex = 1;
                SelectClip(ClipComboBox.Items[1].ToString());
            }
        }

    }
}
