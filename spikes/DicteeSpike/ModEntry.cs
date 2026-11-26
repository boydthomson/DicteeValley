using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData;
using StardewValley.Menus;

namespace DicteeSpike;

/// <summary>Auto-running Step 0 spikes: glyphs/text entry, blocking menu, audio.</summary>
public class ModEntry : Mod
{
    private const string Needed = "éèêëàâçîïôùûœÉÈÊÀÇŒ'’";
    private string phase = "wait_title";
    private int phaseTick;
    private TextBox? titleBox;
    private SpikeMenu? menu;
    private bool gateActive;
    private int reopenCount;
    private int timeAtOpen;
    private int timeAtRelease;
    private readonly List<char> windowChars = new();
    private string SaveName => Environment.GetEnvironmentVariable("DICTEE_SPIKE_SAVE") ?? "";

    public override void Entry(IModHelper helper)
    {
        helper.Events.GameLoop.UpdateTicked += this.OnTick;
        helper.Events.GameLoop.SaveLoaded += this.OnSaveLoaded;
        helper.Events.GameLoop.DayStarted += this.OnDayStarted;
        helper.Events.Display.MenuChanged += this.OnMenuChanged;
        helper.Events.Content.AssetRequested += this.OnAssetRequested;
        helper.Events.GameLoop.GameLaunched += (_, _) =>
        {
            Game1.game1.Window.TextInput += (_, e) => this.windowChars.Add(e.Character);
        };
    }

    private void R(string msg)
    {
        this.Monitor.Log("[SPIKE] " + msg, LogLevel.Info);
        File.AppendAllText(Path.Combine(this.Helper.DirectoryPath, "spike_results.log"), msg + "\n");
    }

    private void Mark(string name) => File.WriteAllText(Path.Combine(this.Helper.DirectoryPath, name), "1");

    private void Next(string p) { this.phase = p; this.phaseTick = 0; }

    private void OnAssetRequested(object? sender, AssetRequestedEventArgs e)
    {
        if (e.NameWithoutLocale.IsEquivalentTo("Data/AudioChanges"))
        {
            e.Edit(asset =>
            {
                var data = asset.AsDictionary<string, AudioCueData>().Data;
                foreach (string ext in new[] { "wav", "ogg" })
                {
                    data["dictee_ac_" + ext] = new AudioCueData
                    {
                        Id = "dictee_ac_" + ext,
                        FilePaths = new List<string> { Path.Combine(this.Helper.DirectoryPath, "assets", "test." + ext) },
                        Category = "Sound",
                        StreamedVorbis = false,
                        Looped = false,
                        UseReverb = false
                    };
                }
                this.R("AUDIO: Data/AudioChanges edited (entries added)");
            });
        }
    }

    private void OnSaveLoaded(object? sender, SaveLoadedEventArgs e)
    {
        this.R($"BLOCK: SaveLoaded fired. activeMenu={Game1.activeClickableMenu?.GetType().Name ?? "null"} time={Game1.timeOfDay}");
        this.gateActive = true;
        this.menu = new SpikeMenu(this.R);
        Game1.activeClickableMenu = this.menu;
        this.timeAtOpen = Game1.timeOfDay;
    }

    private void OnDayStarted(object? sender, DayStartedEventArgs e)
    {
        this.R($"BLOCK: DayStarted fired. activeMenu={Game1.activeClickableMenu?.GetType().Name ?? "null"} (ours still up: {Game1.activeClickableMenu == this.menu})");
    }

    private void OnMenuChanged(object? sender, MenuChangedEventArgs e)
    {
        this.R($"MENU: {e.OldMenu?.GetType().Name ?? "null"} -> {e.NewMenu?.GetType().Name ?? "null"}");
        if (this.gateActive && this.menu != null && !this.menu.AllowClose && e.NewMenu != this.menu)
        {
            this.reopenCount++;
            this.R($"BLOCK: menu was replaced/closed while gate active; reopening (count={this.reopenCount})");
            Game1.activeClickableMenu = this.menu;
        }
    }

    private void OnTick(object? sender, UpdateTickedEventArgs e)
    {
        try { this.Step(); }
        catch (Exception ex) { this.R($"EXCEPTION in phase {this.phase}: {ex}"); Game1.game1.Exit(); }
    }

    private void Step()
    {
        this.phaseTick++;
        switch (this.phase)
        {
            case "wait_title":
                if (Game1.activeClickableMenu is TitleMenu && this.phaseTick > 300)
                {
                    foreach (var (name, font) in new[] { ("smallFont", Game1.smallFont), ("dialogueFont", Game1.dialogueFont), ("tinyFont", Game1.tinyFont) })
                    {
                        string missing = new string(Needed.Where(c => !font.Characters.Contains(c)).ToArray());
                        this.R($"GLYPHS: {name}: missing=[{missing}] ({font.Characters.Count} glyphs in font)");
                    }
                    foreach (string asset in new[] { "Fonts/SmallFont.fr-FR", "Fonts/SpriteFont1.fr-FR", "Fonts/tinyFont.fr-FR", "Fonts/SmallFont", "Fonts/SpriteFont1" })
                    {
                        try
                        {
                            var f = Game1.content.Load<SpriteFont>(asset);
                            this.R($"GLYPHS: asset {asset}: missing=[{new string(Needed.Where(c => !f.Characters.Contains(c)).ToArray())}] ({f.Characters.Count} glyphs)");
                        }
                        catch (Exception ex) { this.R($"GLYPHS: asset {asset}: load failed ({ex.GetType().Name})"); }
                    }
                    this.R($"GLYPHS: SpriteText width of 'cœur'={StardewValley.BellsAndWhistles.SpriteText.getWidthOfString("cœur")} vs 'cur'={StardewValley.BellsAndWhistles.SpriteText.getWidthOfString("cur")}");
                    this.titleBox = new TextBox(Game1.content.Load<Texture2D>("LooseSprites\\textBox"), null, Game1.smallFont, Game1.textColor) { X = 20, Y = 20, Width = 700 };
                    this.titleBox.Selected = true;
                    foreach (char c in Needed) this.titleBox.RecieveTextInput(c);
                    this.R($"TEXT: direct RecieveTextInput -> '{this.titleBox.Text}' equal={this.titleBox.Text == Needed}");
                    this.Shot("spike_text_direct.png", b => this.DrawTextShot(b));
                    this.titleBox.Text = "";
                    this.windowChars.Clear();
                    this.Mark("ready_for_typing");
                    this.Next("typing");
                }
                break;

            case "typing":
                this.titleBox!.Selected = true;
                if (this.phaseTick > 540)
                {
                    this.R($"TEXT: real keyboard path -> TextBox.Text='{this.titleBox.Text}' Window.TextInput chars='{new string(this.windowChars.ToArray())}'");
                    this.Shot("spike_text_typed.png", b => this.DrawTextShot(b));
                    this.titleBox.Selected = false;
                    if (this.SaveName == "") { this.R("No DICTEE_SPIKE_SAVE; stopping after text spike."); Game1.game1.Exit(); return; }
                    this.R($"BLOCK: loading save {this.SaveName}");
                    SaveGame.Load(this.SaveName);
                    Game1.exitActiveMenu();
                    this.Next("loading");
                }
                break;

            case "loading":
                if (Context.IsWorldReady && this.gateActive) this.Next("blocked");
                break;

            case "blocked":
                if (this.phaseTick == 120)
                {
                    this.R($"BLOCK: t+2s menuIsOurs={Game1.activeClickableMenu == this.menu} time={Game1.timeOfDay} shouldTimePass={Game1.shouldTimePass()} canMove={Game1.player.CanMove} playerFree={Context.IsPlayerFree}");
                    Game1.activeClickableMenu?.receiveKeyPress(Keys.Escape);
                    Game1.activeClickableMenu?.receiveKeyPress(Keys.E);
                    Game1.activeClickableMenu?.receiveGamePadButton(Buttons.B);
                    Game1.activeClickableMenu?.receiveGamePadButton(Buttons.Start);
                }
                if (this.phaseTick == 180)
                {
                    this.R($"BLOCK: after simulated Esc/E/B/Start menuIsOurs={Game1.activeClickableMenu == this.menu}");
                    Game1.exitActiveMenu();
                }
                if (this.phaseTick == 240)
                {
                    this.R($"BLOCK: after Game1.exitActiveMenu() menuIsOurs={Game1.activeClickableMenu == this.menu} reopenCount={this.reopenCount}");
                    this.menu!.Box.Selected = true;
                    this.windowChars.Clear();
                    this.Mark("ready_for_escape");
                }
                if (this.phaseTick == 900)
                {
                    this.R($"BLOCK: after real Esc/E keys + 15s: menuIsOurs={Game1.activeClickableMenu == this.menu} keysSeenByMenu=[{string.Join(",", this.menu!.KeysSeen)}] box='{this.menu.Box.Text}' time={Game1.timeOfDay} (opened at {this.timeAtOpen}) reopenCount={this.reopenCount}");
                    this.Shot("spike_block.png", b => this.menu.draw(b));
                    this.menu.AllowClose = true;
                    this.gateActive = false;
                    this.menu.exitThisMenu();
                    this.timeAtRelease = Game1.timeOfDay;
                    this.Next("released");
                }
                break;

            case "released":
                if (this.phaseTick == 60)
                {
                    this.R($"BLOCK: released. activeMenu={Game1.activeClickableMenu?.GetType().Name ?? "null"} canMove={Game1.player.CanMove} playerFree={Context.IsPlayerFree} subscriberNull={Game1.keyboardDispatcher.Subscriber == null}");
                    this.AudioTests();
                }
                if (this.phaseTick == 200) { Game1.playSound("dictee_ac_ogg"); }
                if (this.phaseTick == 720)
                {
                    this.R($"BLOCK: 11s after release time={Game1.timeOfDay} (was {this.timeAtRelease}) -> clock running={Game1.timeOfDay != this.timeAtRelease}");
                    this.R("DONE");
                    Game1.game1.Exit();
                }
                break;
        }
    }

    private void AudioTests()
    {
        string dir = Path.Combine(this.Helper.DirectoryPath, "assets");
        try
        {
            using var s = File.OpenRead(Path.Combine(dir, "test.wav"));
            var fx = SoundEffect.FromStream(s);
            var inst = fx.CreateInstance();
            inst.Play();
            this.R($"AUDIO: wav SoundEffect.FromStream OK duration={fx.Duration.TotalSeconds:0.00}s state={inst.State}");
        }
        catch (Exception ex) { this.R("AUDIO: wav FromStream FAILED: " + ex.Message); }
        try
        {
            using var s = File.OpenRead(Path.Combine(dir, "test.ogg"));
            var fx = SoundEffect.FromStream(s, true);
            this.R($"AUDIO: ogg SoundEffect.FromStream(stream, vorbis:true) OK duration={fx.Duration.TotalSeconds:0.00}s");
            var def = new CueDefinition { name = "dictee_runtime_cue" };
            def.SetSound(fx, Game1.audioEngine.GetCategoryIndex("Sound"), false, false);
            Game1.soundBank.AddCue(def);
            this.R($"AUDIO: runtime CueDefinition added; soundBank.Exists={Game1.soundBank.Exists("dictee_runtime_cue")}");
        }
        catch (Exception ex) { this.R("AUDIO: ogg FromStream/runtime cue FAILED: " + ex.Message); }
        foreach (string id in new[] { "dictee_ac_wav", "dictee_ac_ogg" })
            this.R($"AUDIO: Data/AudioChanges cue '{id}' exists={Game1.soundBank.Exists(id)}");
    }

    private void DrawTextShot(SpriteBatch b)
    {
        this.titleBox!.Draw(b);
        b.DrawString(Game1.smallFont, "smallFont: " + Needed + " genoux s'affronter aujourd'hui", new Vector2(20, 90), Color.Black);
        b.DrawString(Game1.dialogueFont, "dialogueFont: " + Needed, new Vector2(20, 140), Color.Black);
        b.DrawString(Game1.tinyFont, "tinyFont: " + Needed, new Vector2(20, 220), Color.Black);
    }

    private void Shot(string file, Action<SpriteBatch> draw)
    {
        var gd = Game1.graphics.GraphicsDevice;
        int w = Game1.uiViewport.Width > 0 ? Game1.uiViewport.Width : 1280, h = Game1.uiViewport.Height > 0 ? Game1.uiViewport.Height : 720;
        using var rt = new RenderTarget2D(gd, w, h);
        gd.SetRenderTarget(rt);
        gd.Clear(Color.Beige);
        var b = Game1.spriteBatch; // game helpers (drawDialogueBox) draw through the shared batch
        b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
        draw(b);
        b.End();
        gd.SetRenderTarget(null);
        using var fs = File.Create(Path.Combine(this.Helper.DirectoryPath, file));
        rt.SaveAsPng(fs, w, h);
        this.R("SHOT: wrote " + file);
    }
}

/// <summary>Menu that refuses to close unless <see cref="AllowClose"/> is set.</summary>
public class SpikeMenu : IClickableMenu
{
    public bool AllowClose;
    public readonly TextBox Box;
    public readonly List<Keys> KeysSeen = new();
    private readonly Action<string> log;

    public SpikeMenu(Action<string> log)
        : base((Game1.uiViewport.Width - 800) / 2, (Game1.uiViewport.Height - 400) / 2, 800, 400, false)
    {
        this.log = log;
        this.Box = new TextBox(Game1.content.Load<Texture2D>("LooseSprites\\textBox"), null, Game1.smallFont, Game1.textColor)
        { X = this.xPositionOnScreen + 64, Y = this.yPositionOnScreen + 220, Width = 600 };
        this.Box.Selected = true;
    }

    public override bool readyToClose() => this.AllowClose;

    public override void receiveKeyPress(Keys key) { this.KeysSeen.Add(key); }

    public override void receiveGamePadButton(Buttons button) { }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.6f);
        Game1.drawDialogueBox(this.xPositionOnScreen, this.yPositionOnScreen, this.width, this.height, false, true);
        b.DrawString(Game1.dialogueFont, "Dictée — nous / faire / imparfait", new Vector2(this.xPositionOnScreen + 64, this.yPositionOnScreen + 120), Game1.textColor);
        this.Box.Draw(b);
        this.drawMouse(b);
    }
}
