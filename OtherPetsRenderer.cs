using System.Drawing.Drawing2D;

namespace TaskbarQuotaBar;

internal enum PetSpecies
{
    Cat = 0,
    Dog = 1,
    Fish = 2,
    Bird = 3,
    Turtle = 4,
    Frog = 5,
    Pig = 6,
    Duck = 7,
    Plant = 8
}

internal static class OtherPetsRenderer
{
    public static void Draw(
        Graphics g,
        PetSpecies species,
        int variant,
        CatAction action,
        int tick,
        int offsetX,
        float walkX,
        int walkDir,
        int height,
        float gazeX,
        float gazeY,
        bool isLight,
        double hunger)
    {
        float cx = offsetX + walkX;
        float baseY = height - 3.5f;

        // Soft 3D contact shadow under pet (except swimming fish)
        if (species != PetSpecies.Fish)
        {
            Clay3D.DrawGroundShadow(g, cx, baseY + 0.5f, 24f, 5.5f);
        }

        switch (species)
        {
            case PetSpecies.Dog:
                DrawDog(g, variant, action, tick, cx, baseY, walkDir, gazeX, gazeY, isLight);
                break;
            case PetSpecies.Fish:
                DrawFish(g, variant, action, tick, cx, baseY, walkDir, gazeX, gazeY, isLight);
                break;
            case PetSpecies.Bird:
                DrawBird(g, variant, action, tick, cx, baseY, walkDir, gazeX, gazeY, isLight);
                break;
            case PetSpecies.Turtle:
                DrawTurtle(g, variant, action, tick, cx, baseY, walkDir, gazeX, gazeY, isLight);
                break;
            case PetSpecies.Frog:
                DrawFrog(g, variant, action, tick, cx, baseY, walkDir, gazeX, gazeY, isLight);
                break;
            case PetSpecies.Pig:
                DrawPig(g, variant, action, tick, cx, baseY, walkDir, gazeX, gazeY, isLight);
                break;
            case PetSpecies.Duck:
                DrawDuck(g, variant, action, tick, cx, baseY, walkDir, gazeX, gazeY, isLight);
                break;
            case PetSpecies.Plant:
                DrawPlant(g, variant, action, tick, cx, baseY, isLight, hunger);
                break;
        }
    }

    // ==================== DOG (0:Shiba 1:Corgi 2:Golden 3:Husky) ====================
    private static void DrawDog(Graphics g, int variant, CatAction action, int tick, float x, float baseY, int dir, float gx, float gy, bool isLight)
    {
        var (bodyCol, creamCol, outline, eyeCol, floppyEars, bigEars) = variant switch
        {
            1 => (Color.FromArgb(242, 182, 92), Color.FromArgb(255, 252, 245), Color.FromArgb(148, 92, 38), Color.FromArgb(42, 34, 28), false, true),  // Corgi
            2 => (Color.FromArgb(245, 204, 112), Color.FromArgb(255, 236, 185), Color.FromArgb(158, 115, 45), Color.FromArgb(48, 36, 26), true, false), // Golden
            3 => (Color.FromArgb(118, 128, 145), Color.FromArgb(248, 250, 254), Color.FromArgb(62, 70, 84), Color.FromArgb(65, 175, 255), false, false), // Husky (blue eyes!)
            _ => (Color.FromArgb(232, 165, 86), Color.FromArgb(255, 244, 224), Color.FromArgb(132, 82, 38), Color.FromArgb(42, 34, 28), false, false)   // Shiba
        };

        if (action == CatAction.BellyRoll)
        {
            float wiggle = tick % 2 == 0 ? -6f : 6f;
            var st = g.Save();
            g.TranslateTransform(x, baseY - 11f);
            g.RotateTransform(wiggle);
            using (var bB = new SolidBrush(bodyCol))
            using (var cB = new SolidBrush(creamCol))
            using (var pen = new Pen(outline, 1.25f))
            {
                g.FillEllipse(bB, -13f, -4f, 24f, 13.5f);
                g.FillEllipse(cB, -9f, -3f, 16f, 10f);
                g.DrawEllipse(pen, -13f, -4f, 24f, 13.5f);
                float pw = tick % 2 == 0 ? -1.8f : 1.2f;
                g.FillEllipse(cB, -8f, -9f + pw, 4.5f, 5.5f); g.DrawEllipse(pen, -8f, -9f + pw, 4.5f, 5.5f);
                g.FillEllipse(cB, 4f, -9f - pw, 4.5f, 5.5f); g.DrawEllipse(pen, 4f, -9f - pw, 4.5f, 5.5f);
            }
            DrawDogHead(g, -10.5f, -11f, bodyCol, creamCol, outline, eyeCol, floppyEars, bigEars, happy: true, sleeping: false, tongueOut: true, gx: 0, gy: 0, scale: 0.78f);
            g.Restore(st);
            DrawHeart(g, x + 13f, baseY - 26f - (tick % 4), 4.2f, Color.FromArgb(255, 105, 145));
            return;
        }

        bool walking = action == CatAction.Walking;
        bool sleeping = action == CatAction.Sleeping;
        bool happy = action == CatAction.HappyPet;
        bool eatBone = action == CatAction.EatingFish;
        bool eatMeat = action == CatAction.EatingCan;
        bool playBall = action == CatAction.PlayingYarn;
        bool playTug = action == CatAction.PlayingFeather;

        float bob = (walking || playBall) ? (tick % 2 == 0 ? -2.2f : 0f)
                  : happy ? (tick % 2 == 0 ? -1.8f : 0f)
                  : (eatBone || eatMeat) ? (tick % 2 == 0 ? 1.8f : 0.2f)
                  : (tick % 8 < 4 ? 0f : 0.35f);
        float headShake = playTug ? (tick % 2 == 0 ? -2.5f : 2.5f) : 0f;

        var st2 = g.Save();
        if (walking && dir < 0)
        {
            g.TranslateTransform(x, baseY);
            g.ScaleTransform(-1f, 1f);
            g.TranslateTransform(-x, -baseY);
        }

        float wag = sleeping ? 0f : (float)Math.Sin(tick * 1.5) * (happy || playTug ? 5.0f : 2.5f);
        using (var tOut = new Pen(outline, 5.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var tIn = new Pen(bodyCol, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawArc(tOut, x + 7f, baseY - 19f + wag * 0.3f, 10f, 10f, -60, 230);
            g.DrawArc(tIn, x + 7f, baseY - 19f + wag * 0.3f, 10f, 10f, -60, 230);
        }

        float bw = sleeping ? 26f : (variant == 1 ? 24f : 22f);
        float bh = sleeping ? 12.5f : 13.5f;
        using (var cBrush = new SolidBrush(creamCol))
        using (var pen = new Pen(Color.FromArgb(155, outline), 1.0f))
        {
            var body = new RectangleF(x - bw / 2f, baseY - bh + bob * 0.4f, bw, bh);
            Clay3D.FillSphere(g, body, bodyCol, gloss: false);
            g.FillEllipse(cBrush, x - 6.5f, body.Top + 4f, 13f, 8.5f);
            g.DrawEllipse(pen, body);

            float step = (walking || playBall) ? (tick % 2 == 0 ? 2.2f : -2.2f) : 0f;
            Clay3D.FillSphere(g, new RectangleF(x - 8f + step, baseY - 4f, 5f, 3.8f), creamCol, gloss: false);
            g.DrawEllipse(pen, x - 8f + step, baseY - 4f, 5f, 3.8f);
            Clay3D.FillSphere(g, new RectangleF(x + 3f - step, baseY - 4f, 5f, 3.8f), creamCol, gloss: false);
            g.DrawEllipse(pen, x + 3f - step, baseY - 4f, 5f, 3.8f);
        }

        float headTop = sleeping ? baseY - 21f : ((eatBone || eatMeat) ? baseY - 23f + bob : baseY - 26.5f + bob);
        DrawDogHead(g, x + headShake, headTop, bodyCol, creamCol, outline, eyeCol, floppyEars, bigEars, happy, sleeping,
            tongueOut: happy || playBall || ((eatBone || eatMeat) && tick % 2 == 0), gx, gy, scale: 1.0f);

        g.Restore(st2);

        float fOff = (tick % 4) * 1.1f;
        if (happy) DrawHeart(g, x + 14f, headTop - 1f - fOff, 4.2f, Color.FromArgb(255, 105, 145));
        else if (eatBone)
        {
            float bx = x - 14f, by = baseY - 4.5f;
            using var boneB = new SolidBrush(Color.FromArgb(252, 248, 238));
            using var boneP = new Pen(Color.FromArgb(140, 125, 105), 0.9f);
            g.FillRectangle(boneB, bx - 4f, by - 1.5f, 8f, 3f);
            g.FillEllipse(boneB, bx - 5.5f, by - 2.8f, 3.2f, 3.2f); g.FillEllipse(boneB, bx - 5.5f, by - 0.4f, 3.2f, 3.2f);
            g.FillEllipse(boneB, bx + 2.5f, by - 2.8f, 3.2f, 3.2f); g.FillEllipse(boneB, bx + 2.5f, by - 0.4f, 3.2f, 3.2f);
            g.DrawRectangle(boneP, bx - 4f, by - 1.5f, 8f, 3f);
            DrawHeart(g, x + 13f, headTop - 1f - fOff, 3.4f, Color.FromArgb(255, 120, 155));
        }
        else if (eatMeat)
        {
            using var meatB = new SolidBrush(Color.FromArgb(186, 72, 56));
            using var fatB = new SolidBrush(Color.FromArgb(252, 232, 210));
            using var pen = new Pen(Color.FromArgb(115, 38, 28), 0.95f);
            g.FillEllipse(meatB, x - 19f, baseY - 8.5f, 11f, 7f); g.DrawEllipse(pen, x - 19f, baseY - 8.5f, 11f, 7f);
            g.FillEllipse(fatB, x - 15f, baseY - 6.5f, 3.2f, 2.5f);
            DrawHeart(g, x + 14f, headTop - 1.5f - fOff, 4.4f, Color.FromArgb(255, 105, 145));
        }
        else if (playBall)
        {
            float by = baseY - 5f - (tick % 3 == 1 ? 8f : (tick % 3 == 2 ? 3.5f : 0f));
            using var ballB = new SolidBrush(Color.FromArgb(180, 235, 75));
            using var ballP = new Pen(Color.FromArgb(95, 140, 30), 1.0f);
            g.FillEllipse(ballB, x - 19f, by - 4f, 8.5f, 8.5f); g.DrawEllipse(ballP, x - 19f, by - 4f, 8.5f, 8.5f);
        }
        else if (playTug)
        {
            float ry = headTop + 13.5f;
            using var r1 = new Pen(Color.FromArgb(245, 95, 120), 2.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var r2 = new Pen(Color.FromArgb(95, 190, 255), 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(r1, x + headShake - 11f, ry + (tick % 2 == 0 ? -2f : 2f), x + headShake + 11f, ry + (tick % 2 == 0 ? 2f : -2f));
            g.DrawLine(r2, x + headShake - 6f, ry, x + headShake + 6f, ry);
        }
        else if (sleeping) DrawZzz(g, x + 11f, headTop - 2f, tick, isLight);
    }

    private static void DrawDogHead(Graphics g, float x, float headTop, Color bodyCol, Color creamCol, Color outline, Color eyeCol, bool floppyEars, bool bigEars, bool happy, bool sleeping, bool tongueOut, float gx, float gy, float scale)
    {
        using (var bBrush = new SolidBrush(bodyCol))
        using (var cBrush = new SolidBrush(creamCol))
        using (var pen = new Pen(outline, 1.25f))
        {
            if (floppyEars)
            {
                g.FillEllipse(bBrush, x - 14.5f * scale, headTop + 2f * scale, 6.5f * scale, 12.5f * scale);
                g.DrawEllipse(pen, x - 14.5f * scale, headTop + 2f * scale, 6.5f * scale, 12.5f * scale);
                g.FillEllipse(bBrush, x + 8.0f * scale, headTop + 2f * scale, 6.5f * scale, 12.5f * scale);
                g.DrawEllipse(pen, x + 8.0f * scale, headTop + 2f * scale, 6.5f * scale, 12.5f * scale);
            }
            else
            {
                float earH = bigEars ? 7.2f : 4.5f;
                DrawTriEar(g, x - 9.5f * scale, headTop + 5f * scale, x - 11.5f * scale, headTop - earH * scale, x - 3f * scale, headTop + 1.5f * scale, bodyCol, creamCol, outline);
                DrawTriEar(g, x + 9.5f * scale, headTop + 5f * scale, x + 11.5f * scale, headTop - earH * scale, x + 3f * scale, headTop + 1.5f * scale, bodyCol, creamCol, outline);
            }
            var head = new RectangleF(x - 11.5f * scale, headTop, 23f * scale, 18.5f * scale);
            Clay3D.FillSphere(g, head, bodyCol, gloss: true);
            g.FillEllipse(cBrush, x - 9.5f * scale, headTop + 7.5f * scale, 19f * scale, 10.5f * scale);
            g.DrawEllipse(pen, head);
            g.FillEllipse(cBrush, x - 6.5f * scale, headTop + 4.8f * scale, 3.0f * scale, 1.8f * scale);
            g.FillEllipse(cBrush, x + 3.5f * scale, headTop + 4.8f * scale, 3.0f * scale, 1.8f * scale);
        }
        float eyeY = headTop + 9.0f * scale;
        DrawSimpleEyes(g, x, eyeY, eyeCol, happy, sleeping, gx, gy);
        using (var noseB = new SolidBrush(Color.FromArgb(45, 36, 32)))
            g.FillEllipse(noseB, x - 2.0f * scale, eyeY + 1.8f * scale, 4.0f * scale, 2.8f * scale);
        if (tongueOut)
        {
            using var tongue = new SolidBrush(Color.FromArgb(255, 120, 145));
            g.FillEllipse(tongue, x - 2.2f * scale, eyeY + 4.8f * scale, 4.4f * scale, 4.0f * scale);
        }
    }

    // ==================== FISH (0:Goldfish 1:Clownfish 2:BlueTang 3:Koi) ====================
    private static void DrawFish(Graphics g, int variant, CatAction action, int tick, float cx, float baseY, int dir, float gx, float gy, bool isLight)
    {
        var (bodyCol, finCol, bellyCol, outline) = variant switch
        {
            1 => (Color.FromArgb(255, 118, 42), Color.FromArgb(255, 150, 62), Color.FromArgb(255, 255, 255), Color.FromArgb(42, 36, 36)),      // Clownfish
            2 => (Color.FromArgb(48, 128, 245), Color.FromArgb(255, 224, 65), Color.FromArgb(88, 168, 255), Color.FromArgb(24, 58, 138)),     // Blue Tang
            3 => (Color.FromArgb(252, 250, 246), Color.FromArgb(245, 238, 228), Color.FromArgb(255, 255, 255), Color.FromArgb(148, 122, 110)), // Koi
            _ => (Color.FromArgb(255, 132, 62), Color.FromArgb(255, 188, 110), Color.FromArgb(255, 224, 178), Color.FromArgb(175, 72, 22))     // Goldfish
        };

        bool happy = action == CatAction.HappyPet;
        bool spin = action == CatAction.BellyRoll;
        bool eatPellet = action == CatAction.EatingFish;
        bool eatShrimp = action == CatAction.EatingCan;
        bool sleeping = action == CatAction.Sleeping;
        bool bubbles = action == CatAction.PlayingYarn;
        bool tap = action == CatAction.PlayingFeather;

        float swimY = baseY - 15.5f + (float)Math.Sin(tick * 0.65) * (sleeping ? 1.0f : 3.2f);
        float dashX = tap ? (tick % 2 == 0 ? 5.5f : -5.5f) : 0f;
        if (happy) swimY -= (tick % 2 == 0 ? 2.5f : 0f);

        var st = g.Save();
        g.TranslateTransform(cx + dashX, swimY);
        if (spin) g.RotateTransform((tick * 45) % 360);
        else if (dir < 0) g.ScaleTransform(-1f, 1f);

        float tailSwing = sleeping ? 0f : (float)Math.Sin(tick * 1.6) * (tap || spin ? 5.5f : 3.5f);

        using (var finB = new SolidBrush(finCol))
        using (var pen = new Pen(outline, 1.15f) { LineJoin = LineJoin.Round })
        {
            var tail = new[] { new PointF(-9f, 0f), new PointF(-17f, -7.5f + tailSwing), new PointF(-14f, tailSwing * 0.4f), new PointF(-17f, 7.5f + tailSwing) };
            g.FillPolygon(finB, tail); g.DrawPolygon(pen, tail);
            var topFin = new[] { new PointF(-5f, -7f), new PointF(-1f, -12.5f), new PointF(4f, -7f) };
            g.FillPolygon(finB, topFin); g.DrawPolygon(pen, topFin);
        }

        using (var bellyB = new SolidBrush(bellyCol))
        using (var pen = new Pen(Color.FromArgb(155, outline), 1.0f))
        {
            Clay3D.FillSphere(g, new RectangleF(-11f, -8.5f, 22f, 17f), bodyCol, gloss: true);
            if (variant == 1)
            {
                // Clownfish white stripes
                using var stripeB = new SolidBrush(Color.White);
                g.FillRectangle(stripeB, -5f, -7.5f, 3.2f, 15f);
                g.FillRectangle(stripeB, 1.5f, -7.5f, 3.0f, 15f);
            }
            else if (variant == 3)
            {
                // Koi red & black spots
                using var redB = new SolidBrush(Color.FromArgb(238, 62, 48));
                using var blkB = new SolidBrush(Color.FromArgb(45, 45, 50));
                g.FillEllipse(redB, -5f, -7f, 7.5f, 6.5f);
                g.FillEllipse(redB, 2.5f, -5.5f, 5.5f, 5f);
                g.FillEllipse(blkB, -8f, -1f, 4.5f, 4.5f);
            }
            else
            {
                g.FillEllipse(bellyB, -5f, 0.5f, 13f, 7.5f);
            }
            g.DrawEllipse(pen, -11f, -8.5f, 22f, 17f);
            using var finB = new SolidBrush(finCol);
            g.FillEllipse(finB, -2f, 1f, 6.5f, 4.2f); g.DrawEllipse(pen, -2f, 1f, 6.5f, 4.2f);
        }

        if (happy || spin)
        {
            using var ep = new Pen(Color.FromArgb(40, 30, 25), 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(ep, 3.2f, -3.8f, 4.2f, 3.5f, 195, 150);
        }
        else if (sleeping)
        {
            using var ep = new Pen(Color.FromArgb(40, 30, 25), 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(ep, 3.4f, -2.5f, 4.0f, 2.8f, 15, 150);
        }
        else
        {
            using var eb = new SolidBrush(Color.FromArgb(35, 30, 30));
            using var wb = new SolidBrush(Color.White);
            g.FillEllipse(eb, 3.5f + gx * 0.7f, -4.0f + gy * 0.7f, 4.0f, 4.2f);
            g.FillEllipse(wb, 4.3f + gx * 0.7f, -3.3f + gy * 0.7f, 1.5f, 1.5f);
        }
        using (var blush = new SolidBrush(Color.FromArgb(140, 255, 120, 150)))
            g.FillEllipse(blush, 2.5f, 0.8f, 3.6f, 2.2f);

        if ((eatPellet || eatShrimp || bubbles) && tick % 2 == 0)
        {
            using var mb = new SolidBrush(Color.FromArgb(240, 100, 120));
            g.FillEllipse(mb, 9.2f, -1.2f, 3.2f, 3.2f);
        }
        g.Restore(st);

        var bubCol = isLight ? Color.FromArgb(190, 65, 155, 235) : Color.FromArgb(215, 155, 225, 255);
        using (var bubPen = new Pen(bubCol, 1.1f))
        {
            float bx = cx + dir * 13f;
            float bOff = (tick % 6) * 2.2f;
            g.DrawEllipse(bubPen, bx, swimY - 4f - bOff, 3.5f, 3.5f);
            if (bubbles)
            {
                g.DrawEllipse(bubPen, bx + 4f, swimY - 9f - bOff * 0.8f, 5.2f, 5.2f);
                g.DrawEllipse(bubPen, bx - 2f, swimY - 14f - (tick % 4) * 2f, 4.0f, 4.0f);
                g.DrawEllipse(bubPen, bx + 7f, swimY - 2f - bOff * 1.1f, 3.2f, 3.2f);
            }
        }
        if (tap)
        {
            float r = 4f + (tick % 4) * 3.5f;
            using var rp = new Pen(Color.FromArgb(180, 145, 220, 255), 1.1f);
            g.DrawEllipse(rp, cx - r, 4f, r * 2f, r * 0.7f);
        }
        if (eatPellet)
        {
            using var pel = new SolidBrush(Color.FromArgb(215, 145, 70));
            float py = (tick % 4) * 3.5f + 4f;
            g.FillEllipse(pel, cx + dir * 13f, py, 2.8f, 2.8f);
            g.FillEllipse(pel, cx + dir * 16f, py + 4f, 2.5f, 2.5f);
        }
        if (eatShrimp)
        {
            using var sh = new SolidBrush(Color.FromArgb(255, 130, 115));
            g.FillPie(sh, cx + dir * 12f, swimY - 4f, 7f, 6f, 0, 220);
            DrawHeart(g, cx, swimY - 14f - (tick % 4), 4.0f, Color.FromArgb(255, 110, 150));
        }
        if (happy || spin) DrawHeart(g, cx, swimY - 14f - (tick % 4), 4.0f, Color.FromArgb(255, 110, 150));
        if (sleeping) DrawZzz(g, cx + 10f, swimY - 14f, tick, isLight);
    }

    // ==================== BIRD (0:Cockatiel 1:JavaSparrow 2:Budgie 3:Penguin) ====================
    private static void DrawBird(Graphics g, int variant, CatAction action, int tick, float x, float baseY, int dir, float gx, float gy, bool isLight)
    {
        var (bodyCol, wingCol, outline, beakCol, cheekCol, hasCrest, isPenguin) = variant switch
        {
            1 => (Color.FromArgb(252, 252, 254), Color.FromArgb(230, 232, 240), Color.FromArgb(135, 138, 150), Color.FromArgb(255, 132, 158), Color.FromArgb(255, 175, 195), false, false), // White Java Sparrow
            2 => (Color.FromArgb(105, 192, 252), Color.FromArgb(62, 145, 222), Color.FromArgb(42, 95, 158), Color.FromArgb(245, 215, 105), Color.FromArgb(245, 250, 255), false, false),     // Blue Budgie
            3 => (Color.FromArgb(52, 58, 72), Color.FromArgb(38, 42, 54), Color.FromArgb(28, 30, 38), Color.FromArgb(255, 165, 55), Color.FromArgb(255, 155, 175), false, true),              // Penguin
            _ => (Color.FromArgb(255, 245, 200), Color.FromArgb(235, 215, 145), Color.FromArgb(145, 118, 60), Color.FromArgb(245, 158, 65), Color.FromArgb(255, 125, 85), true, false)        // Cockatiel
        };

        bool flying = !isPenguin && action is CatAction.Walking or CatAction.PlayingFeather;
        bool singing = action == CatAction.PlayingYarn;
        bool puff = action == CatAction.BellyRoll;
        bool happy = action == CatAction.HappyPet;
        bool sleeping = action == CatAction.Sleeping;
        bool eatSeed = action == CatAction.EatingFish;
        bool eatFruit = action == CatAction.EatingCan;

        float flyY = action == CatAction.PlayingFeather ? (isPenguin ? (tick % 2 == 0 ? -3f : 0f) : -8.5f + (tick % 2 == 0 ? -3.0f : 1.5f))
                   : flying ? -5.0f + (tick % 2 == 0 ? -2.2f : 0.8f)
                   : singing ? (tick % 2 == 0 ? -1.8f : 0f)
                   : 0f;
        float y = baseY + flyY;

        if (!flying)
        {
            using var fPen = new Pen(Color.FromArgb(235, 135, 75), 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(fPen, x - 3.5f, y - 4f, x - 4.5f, y);
            g.DrawLine(fPen, x + 3.5f, y - 4f, x + 4.5f, y);
        }

        if (hasCrest)
        {
            using var crestPen = new Pen(Color.FromArgb(245, 195, 55), 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(crestPen, x - 2f, y - (puff ? 28f : 30f), 6f, 8f, 180, 120);
        }

        float bw = puff ? 27f : 22f;
        float bh = puff ? 22f : 21f;
        float puffSway = puff ? (tick % 2 == 0 ? -1.5f : 1.5f) : 0f;
        using (var bBrush = new SolidBrush(bodyCol))
        using (var wBrush = new SolidBrush(wingCol))
        using (var pen = new Pen(outline, 1.25f))
        {
            var body = new RectangleF(x - bw / 2f + puffSway, y - bh - 2.5f, bw, bh);
            Clay3D.FillSphere(g, body, bodyCol, gloss: true);
            if (isPenguin)
            {
                // White penguin belly & face!
                using var wb = new SolidBrush(Color.FromArgb(250, 250, 252));
                g.FillEllipse(wb, x - bw * 0.34f + puffSway, y - bh * 0.78f - 1.5f, bw * 0.68f, bh * 0.75f);
            }
            else if (variant == 2)
            {
                using var wb = new SolidBrush(Color.White);
                g.FillEllipse(wb, x - 7.5f + puffSway, y - 22f, 15f, 9f);
            }
            g.DrawEllipse(pen, body);

            float wingY = (flying || action == CatAction.PlayingFeather) ? (tick % 2 == 0 ? -9f : 3f) : (happy || singing ? -3.5f : 0f);
            g.FillEllipse(wBrush, x - bw / 2f - 3.5f + puffSway, y - 16f + wingY * 0.6f, 6.5f, 9f); g.DrawEllipse(pen, x - bw / 2f - 3.5f + puffSway, y - 16f + wingY * 0.6f, 6.5f, 9f);
            g.FillEllipse(wBrush, x + bw / 2f - 3.0f + puffSway, y - 16f + wingY * 0.6f, 6.5f, 9f); g.DrawEllipse(pen, x + bw / 2f - 3.0f + puffSway, y - 16f + wingY * 0.6f, 6.5f, 9f);
        }

        float eyeY = y - 16.5f;
        DrawSimpleEyes(g, x + puffSway, eyeY, isPenguin ? Color.FromArgb(25, 25, 30) : Color.FromArgb(35, 32, 30), happy || puff || singing, sleeping, gx, gy);

        using (var cheek = new SolidBrush(cheekCol))
        {
            g.FillEllipse(cheek, x - 8.8f + puffSway, eyeY + 1.5f, 4.0f, 3.2f);
            g.FillEllipse(cheek, x + 4.8f + puffSway, eyeY + 1.5f, 4.0f, 3.2f);
        }
        using (var beakB = new SolidBrush(beakCol))
        using (var beakP = new Pen(Color.FromArgb(145, 85, 35), 0.9f))
        {
            var beak = new[] { new PointF(x - 2.4f + puffSway, eyeY + 2.0f), new PointF(x + 2.4f + puffSway, eyeY + 2.0f), new PointF(x + puffSway, eyeY + (singing && tick % 2 == 0 ? 7.2f : 5.6f)) };
            g.FillPolygon(beakB, beak); g.DrawPolygon(beakP, beak);
        }

        float fOff = (tick % 4) * 1.4f;
        if (singing)
        {
            using var mf = new Font("Segoe UI", 9f, FontStyle.Bold);
            using var mb1 = new SolidBrush(Color.FromArgb(100, 205, 255));
            using var mb2 = new SolidBrush(Color.FromArgb(255, 155, 195));
            g.DrawString("♪", mf, mb1, x + 11f, y - 28f - fOff);
            g.DrawString("♫", mf, mb2, x - 18f, y - 24f - fOff * 0.8f);
        }
        else if (happy || puff) DrawHeart(g, x + 13f, y - 27f - fOff, 4.2f, Color.FromArgb(255, 105, 145));
        else if (eatSeed)
        {
            using var seed = new SolidBrush(Color.FromArgb(245, 200, 85));
            g.FillEllipse(seed, x - 7f, baseY - 3f, 2.8f, 2.8f);
            g.FillEllipse(seed, x - 2f, baseY - 2.5f, 2.8f, 2.8f);
            g.FillEllipse(seed, x + 3f, baseY - 3f, 2.8f, 2.8f);
        }
        else if (eatFruit)
        {
            using var ap = new SolidBrush(Color.FromArgb(245, 85, 95));
            g.FillRectangle(ap, x - 14f, baseY - 6f, 5.5f, 5.5f);
            DrawHeart(g, x + 12f, y - 26f - fOff, 3.8f, Color.FromArgb(255, 105, 145));
        }
        else if (sleeping) DrawZzz(g, x + 10f, y - 27f, tick, isLight);
    }

    // ==================== TURTLE (0:Green 1:RedEar 2:GoldenTortoise 3:Sakura) ====================
    private static void DrawTurtle(Graphics g, int variant, CatAction action, int tick, float cx, float baseY, int dir, float gx, float gy, bool isLight)
    {
        var (shellCol, shellRim, skinCol, outline, redEar) = variant switch
        {
            1 => (Color.FromArgb(48, 118, 72), Color.FromArgb(165, 175, 108), Color.FromArgb(115, 178, 105), Color.FromArgb(32, 76, 44), true),    // Red-eared slider
            2 => (Color.FromArgb(218, 168, 68), Color.FromArgb(245, 218, 140), Color.FromArgb(232, 206, 152), Color.FromArgb(132, 92, 28), false), // Golden tortoise
            3 => (Color.FromArgb(245, 162, 188), Color.FromArgb(255, 222, 232), Color.FromArgb(255, 235, 240), Color.FromArgb(175, 92, 118), false), // Sakura turtle
            _ => (Color.FromArgb(72, 152, 92), Color.FromArgb(196, 178, 118), Color.FromArgb(138, 204, 128), Color.FromArgb(46, 98, 56), false)    // Green turtle
        };

        bool hiding = action is CatAction.Sleeping or CatAction.Startled or CatAction.BellyRoll;
        bool walking = action == CatAction.Walking;
        bool happy = action == CatAction.HappyPet;
        bool eatLeaf = action == CatAction.EatingFish;
        bool eatBerry = action == CatAction.EatingCan;
        bool sunny = action == CatAction.PlayingYarn;
        bool peek = action == CatAction.PlayingFeather;
        float shellWobble = (action == CatAction.BellyRoll && tick % 2 == 0) ? -1.5f : 0f;

        var st = g.Save();
        g.TranslateTransform(cx + shellWobble, baseY);
        if (dir < 0) g.ScaleTransform(-1f, 1f);

        if (!hiding)
        {
            float step = walking ? (tick % 2 == 0 ? 1.8f : -1.8f) : 0f;
            using var sB = new SolidBrush(skinCol);
            using var pen = new Pen(outline, 1.15f);
            g.FillEllipse(sB, -10f + step, -5.5f, 6f, 5.5f); g.DrawEllipse(pen, -10f + step, -5.5f, 6f, 5.5f);
            g.FillEllipse(sB, 3f - step, -5.5f, 6f, 5.5f); g.DrawEllipse(pen, 3f - step, -5.5f, 6f, 5.5f);

            float headX = peek ? (tick % 2 == 0 ? 15.5f : 8.5f) : ((eatLeaf || eatBerry) ? 13f : 11f);
            float headY = peek ? (tick % 2 == 0 ? -17f : -13f) : ((eatLeaf || eatBerry) ? -11f + (tick % 2 == 0 ? 1.6f : 0f) : -14.5f);
            g.FillEllipse(sB, headX - 5.5f, headY, 11.5f, 10f); g.DrawEllipse(pen, headX - 5.5f, headY, 11.5f, 10f);

            if (happy || sunny)
            {
                using var ep = new Pen(Color.FromArgb(35, 55, 35), 1.35f);
                g.DrawArc(ep, headX - 0.5f, headY + 2.2f, 4f, 3.2f, 195, 150);
            }
            else
            {
                using var eb = new SolidBrush(Color.FromArgb(35, 45, 35));
                using var wb = new SolidBrush(Color.White);
                g.FillEllipse(eb, headX + 0.5f, headY + 2.2f, 3.2f, 3.4f);
                g.FillEllipse(wb, headX + 1.2f, headY + 2.8f, 1.2f, 1.2f);
            }
            using var bl = new SolidBrush(redEar ? Color.FromArgb(235, 55, 55) : Color.FromArgb(135, 255, 130, 155));
            g.FillEllipse(bl, headX - (redEar ? 3.5f : 1f), headY + (redEar ? 4.0f : 5.8f), redEar ? 4.2f : 3.2f, 2.2f);
        }

        using (var rimB = new SolidBrush(shellRim))
        using (var pen = new Pen(Color.FromArgb(165, outline), 1.05f))
        {
            using (var domePath = new GraphicsPath())
            {
                domePath.AddPie(-13f, -20f, 26f, 32f, 180, 180);
                Clay3D.FillPathSphere(g, domePath, new RectangleF(-13f, -20f, 26f, 16f), shellCol, gloss: true);
            }
            g.DrawPie(pen, -13f, -20f, 26f, 32f, 180, 180);
            g.DrawArc(pen, -7f, -17f, 14f, 16f, 200, 140);
            g.FillRectangle(rimB, -13.5f, -5.5f, 27f, 3.5f);
            g.DrawRectangle(pen, -13.5f, -5.5f, 27f, 3.5f);
        }

        if (eatLeaf) { using var leaf = new SolidBrush(Color.FromArgb(115, 225, 95)); g.FillEllipse(leaf, 16f, -6.5f, 8f, 4.8f); }
        else if (eatBerry)
        {
            using var berry = new SolidBrush(Color.FromArgb(245, 68, 92));
            using var top = new SolidBrush(Color.FromArgb(85, 195, 85));
            g.FillEllipse(berry, 16f, -7.5f, 6.5f, 7f); g.FillEllipse(top, 17f, -9f, 4.5f, 2.2f);
        }
        g.Restore(st);

        if (sunny) DrawSun(g, cx + 14f, baseY - 30f, tick);
        if (happy || eatBerry) DrawHeart(g, cx + 10f, baseY - 25f - (tick % 4), 4.0f, Color.FromArgb(255, 105, 145));
        if (action == CatAction.Sleeping) DrawZzz(g, cx + 8f, baseY - 24f, tick, isLight);
    }

    // ==================== FROG (0:TreeFrog 1:BlueDart 2:PacmanYellow 3:Sakura) ====================
    private static void DrawFrog(Graphics g, int variant, CatAction action, int tick, float cx, float baseY, int dir, float gx, float gy, bool isLight)
    {
        var (bodyCol, bellyCol, outline, spotted) = variant switch
        {
            1 => (Color.FromArgb(58, 138, 248), Color.FromArgb(165, 212, 255), Color.FromArgb(28, 62, 138), true),    // Blue Dart Frog
            2 => (Color.FromArgb(248, 214, 98), Color.FromArgb(255, 245, 198), Color.FromArgb(158, 122, 36), false),  // Cream Pacman Frog
            3 => (Color.FromArgb(255, 172, 198), Color.FromArgb(255, 238, 244), Color.FromArgb(178, 88, 118), false), // Sakura Frog
            _ => (Color.FromArgb(112, 206, 98), Color.FromArgb(222, 246, 198), Color.FromArgb(52, 118, 48), false)    // Green Tree Frog
        };

        bool jumping = action is CatAction.Walking or CatAction.PlayingYarn;
        bool croak = action == CatAction.PlayingFeather;
        bool roll = action == CatAction.BellyRoll;
        bool happy = action == CatAction.HappyPet;
        bool sleeping = action == CatAction.Sleeping;
        bool eatBug = action == CatAction.EatingFish;
        bool eatBerry = action == CatAction.EatingCan;

        if (roll)
        {
            var st = g.Save();
            g.TranslateTransform(cx, baseY - 10f);
            g.RotateTransform(tick % 2 == 0 ? 170f : 190f);
            using var bB = new SolidBrush(bodyCol);
            using var belB = new SolidBrush(bellyCol);
            using var pen = new Pen(outline, 1.25f);
            g.FillEllipse(bB, -12f, -8f, 24f, 15f); g.FillEllipse(belB, -8f, -5f, 16f, 10f); g.DrawEllipse(pen, -12f, -8f, 24f, 15f);
            g.Restore(st);
            DrawHeart(g, cx + 12f, baseY - 24f - (tick % 4), 4.2f, Color.FromArgb(255, 105, 145));
            return;
        }

        float jumpY = action == CatAction.PlayingYarn ? (tick % 3 == 1 ? -12f : (tick % 3 == 2 ? -5f : 0f))
                    : (jumping ? (tick % 3 == 1 ? -7.5f : (tick % 3 == 2 ? -3f : 0f)) : 0f);
        float y = baseY + jumpY;

        using (var belB = new SolidBrush(bellyCol))
        using (var pen = new Pen(Color.FromArgb(155, outline), 1.0f))
        {
            Clay3D.FillSphere(g, new RectangleF(cx - 12.5f, y - 15.5f, 25f, 15.5f), bodyCol, gloss: true);
            float sac = (croak && tick % 2 == 0) ? 3.5f : 0f;
            g.FillEllipse(belB, cx - 8f - sac, y - 9.5f - sac * 0.5f, 16f + sac * 2f, 9f + sac);
            if (spotted)
            {
                using var sp = new SolidBrush(Color.FromArgb(28, 52, 118));
                g.FillEllipse(sp, cx - 9f, y - 14f, 3.2f, 2.5f);
                g.FillEllipse(sp, cx + 6f, y - 14f, 3.2f, 2.5f);
            }
            g.DrawEllipse(pen, cx - 12.5f, y - 15.5f, 25f, 15.5f);
            Clay3D.FillSphere(g, new RectangleF(cx - 10.5f, y - 22.5f, 9f, 9f), bodyCol, gloss: false); g.DrawEllipse(pen, cx - 10.5f, y - 22.5f, 9f, 9f);
            Clay3D.FillSphere(g, new RectangleF(cx + 1.5f, y - 22.5f, 9f, 9f), bodyCol, gloss: false); g.DrawEllipse(pen, cx + 1.5f, y - 22.5f, 9f, 9f);
        }

        if (happy || croak)
        {
            using var ep = new Pen(Color.FromArgb(30, 55, 30), 1.45f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(ep, cx - 8.2f, y - 19.5f, 4.4f, 3.6f, 195, 150); g.DrawArc(ep, cx + 3.8f, y - 19.5f, 4.4f, 3.6f, 195, 150);
        }
        else if (sleeping)
        {
            using var ep = new Pen(Color.FromArgb(30, 55, 30), 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(ep, cx - 8.0f, y - 18.5f, 4.2f, 2.8f, 15, 150); g.DrawArc(ep, cx + 3.8f, y - 18.5f, 4.2f, 2.8f, 15, 150);
        }
        else
        {
            using var wb = new SolidBrush(Color.White);
            using var pb = new SolidBrush(Color.FromArgb(30, 35, 30));
            g.FillEllipse(wb, cx - 9.0f, y - 21.0f, 6.0f, 6.0f); g.FillEllipse(wb, cx + 3.0f, y - 21.0f, 6.0f, 6.0f);
            g.FillEllipse(pb, cx - 7.3f + gx * 1.1f, y - 19.3f + gy * 0.9f, 2.8f, 2.8f);
            g.FillEllipse(pb, cx + 4.7f + gx * 1.1f, y - 19.3f + gy * 0.9f, 2.8f, 2.8f);
        }

        using (var bl = new SolidBrush(Color.FromArgb(145, 255, 130, 160)))
        { g.FillEllipse(bl, cx - 10.5f, y - 12.0f, 4.2f, 2.5f); g.FillEllipse(bl, cx + 6.3f, y - 12.0f, 4.2f, 2.5f); }
        using (var mp = new Pen(outline, 1.15f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(mp, cx - 5.5f, y - 14.0f, 11f, 5.0f, 15, 150);

        if (eatBug && tick % 2 == 0)
        {
            using var tPen = new Pen(Color.FromArgb(255, 115, 145), 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(tPen, cx, y - 10f, cx + 15f, y - 20f);
            using var bugB = new SolidBrush(Color.FromArgb(55, 55, 65));
            g.FillEllipse(bugB, cx + 14f, y - 21.5f, 3.8f, 3.8f);
        }
        else if (eatBerry)
        {
            using var bb = new SolidBrush(Color.FromArgb(88, 95, 215));
            g.FillEllipse(bb, cx + 12f, y - 7f, 5.5f, 5.5f);
            DrawHeart(g, cx + 12f, y - 25f - (tick % 4), 4.0f, Color.FromArgb(255, 105, 145));
        }
        else if (croak)
        {
            using var sw = new Pen(Color.FromArgb(165, 235, 140), 1.4f);
            g.DrawArc(sw, cx + 11f, y - 22f, 7f, 10f, -50, 100);
            g.DrawArc(sw, cx + 15f, y - 24f, 8f, 14f, -50, 100);
        }
        if (happy) DrawHeart(g, cx + 12f, y - 25f - (tick % 4), 4.0f, Color.FromArgb(255, 105, 145));
        if (sleeping) DrawZzz(g, cx + 10f, y - 25f, tick, isLight);
    }

    // ==================== PIG (0:Pink 1:Black 2:Spotted 3:Golden) ====================
    private static void DrawPig(Graphics g, int variant, CatAction action, int tick, float x, float baseY, int dir, float gx, float gy, bool isLight)
    {
        var (bodyCol, snoutCol, outline, spotted) = variant switch
        {
            1 => (Color.FromArgb(62, 65, 75), Color.FromArgb(235, 145, 168), Color.FromArgb(28, 30, 38), false),      // Black pig
            2 => (Color.FromArgb(250, 248, 246), Color.FromArgb(255, 152, 175), Color.FromArgb(92, 92, 102), true),  // Spotted pig
            3 => (Color.FromArgb(255, 214, 82), Color.FromArgb(255, 168, 95), Color.FromArgb(168, 118, 22), false),  // Golden lucky pig
            _ => (Color.FromArgb(255, 182, 198), Color.FromArgb(255, 142, 168), Color.FromArgb(182, 95, 118), false) // Pink pig
        };

        if (action == CatAction.BellyRoll)
        {
            var st = g.Save();
            g.TranslateTransform(x, baseY - 11f);
            g.RotateTransform(tick % 2 == 0 ? 168f : 192f);
            using var bB = new SolidBrush(bodyCol);
            using var pen = new Pen(outline, 1.25f);
            g.FillEllipse(bB, -13f, -8f, 26f, 15f); g.DrawEllipse(pen, -13f, -8f, 26f, 15f);
            g.Restore(st);
            DrawHeart(g, x + 13f, baseY - 25f - (tick % 4), 4.4f, Color.FromArgb(255, 105, 145));
            return;
        }

        bool zoom = action == CatAction.PlayingYarn;
        bool rubNose = action == CatAction.PlayingFeather;
        bool walking = action == CatAction.Walking || zoom;
        bool happy = action == CatAction.HappyPet || rubNose;
        bool sleeping = action == CatAction.Sleeping;
        bool eatApple = action == CatAction.EatingFish;
        bool eatCarrot = action == CatAction.EatingCan;

        float zoomX = zoom ? (tick % 2 == 0 ? -5f : 5f) : 0f;
        float bob = walking ? (tick % 2 == 0 ? -2.2f : 0f) : (happy ? (tick % 2 == 0 ? -1.6f : 0f) : 0f);
        float px = x + zoomX;

        if (zoom)
        {
            using var dust = new SolidBrush(Color.FromArgb(140, 235, 235, 235));
            g.FillEllipse(dust, px - 18f, baseY - 6f, 5f, 5f); g.FillEllipse(dust, px - 22f, baseY - 4f, 4f, 4f);
        }

        using (var tp = new Pen(outline, 1.3f)) g.DrawArc(tp, px + 10f, baseY - 12f, 5.5f, 5.5f, -40, 260);

        using (var pen = new Pen(Color.FromArgb(155, outline), 1.0f))
        {
            Clay3D.FillSphere(g, new RectangleF(px - 12.5f, baseY - 16f + bob * 0.4f, 25f, 14.5f), bodyCol, gloss: false);
            if (spotted)
            {
                using var sp = new SolidBrush(Color.FromArgb(55, 58, 66));
                g.FillEllipse(sp, px - 9f, baseY - 14f, 7f, 6f);
                g.FillEllipse(sp, px + 3f, baseY - 11f, 6f, 5f);
            }
            g.DrawEllipse(pen, px - 12.5f, baseY - 16f + bob * 0.4f, 25f, 14.5f);
            using var hoof = new SolidBrush(outline);
            float step = walking ? (tick % 2 == 0 ? 2.2f : -2.2f) : 0f;
            g.FillEllipse(hoof, px - 8f + step, baseY - 3.5f, 4.5f, 3.5f);
            g.FillEllipse(hoof, px + 3.5f - step, baseY - 3.5f, 4.5f, 3.5f);
        }

        float headTop = sleeping ? baseY - 22f : baseY - 26.5f + bob;
        using (var pen = new Pen(Color.FromArgb(155, outline), 1.0f))
        {
            DrawTriEar(g, px - 9f, headTop + 4f, px - 12.5f, headTop - 2.5f, px - 3.5f, headTop + 1f, spotted ? Color.FromArgb(55, 58, 66) : bodyCol, snoutCol, outline);
            DrawTriEar(g, px + 9f, headTop + 4f, px + 12.5f, headTop - 2.5f, px + 3.5f, headTop + 1f, bodyCol, snoutCol, outline);
            Clay3D.FillSphere(g, new RectangleF(px - 11.5f, headTop, 23f, 18.5f), bodyCol, gloss: true); g.DrawEllipse(pen, px - 11.5f, headTop, 23f, 18.5f);

            float sGrow = (rubNose && tick % 2 == 0) ? 1.5f : 0f;
            Clay3D.FillSphere(g, new RectangleF(px - 4.8f - sGrow, headTop + 9.5f - sGrow * 0.5f, 9.6f + sGrow * 2f, 6.2f + sGrow), rubNose ? Color.FromArgb(255, 115, 150) : snoutCol, gloss: true);
            g.DrawEllipse(pen, px - 4.8f - sGrow, headTop + 9.5f - sGrow * 0.5f, 9.6f + sGrow * 2f, 6.2f + sGrow);
            using var nos = new SolidBrush(outline);
            g.FillEllipse(nos, px - 2.6f, headTop + 11.5f, 1.8f, 2.2f); g.FillEllipse(nos, px + 0.8f, headTop + 11.5f, 1.8f, 2.2f);
        }

        DrawSimpleEyes(g, px, headTop + 7.2f, variant == 1 ? Color.FromArgb(255, 225, 145) : Color.FromArgb(48, 32, 38), happy, sleeping, gx, gy);

        if (eatApple)
        {
            using var ap = new SolidBrush(Color.FromArgb(240, 75, 75));
            using var lf = new SolidBrush(Color.FromArgb(95, 195, 85));
            g.FillEllipse(ap, px - 18f, baseY - 7f, 7f, 6.8f); g.FillEllipse(lf, px - 15f, baseY - 9f, 3.5f, 2.2f);
        }
        else if (eatCarrot)
        {
            using var car = new SolidBrush(Color.FromArgb(250, 145, 45));
            using var lf = new SolidBrush(Color.FromArgb(85, 195, 75));
            g.FillPolygon(car, new[] { new PointF(px - 20f, baseY - 2f), new PointF(px - 13f, baseY - 8f), new PointF(px - 11f, baseY - 5f) });
            g.FillEllipse(lf, px - 14f, baseY - 10f, 4f, 2.8f);
            DrawHeart(g, px + 13f, headTop - 1f - (tick % 4), 4.0f, Color.FromArgb(255, 105, 145));
        }
        if (happy) DrawHeart(g, px + 13f, headTop - 1f - (tick % 4), 4.2f, Color.FromArgb(255, 105, 145));
        if (sleeping) DrawZzz(g, px + 11f, headTop - 2f, tick, isLight);
    }

    // ==================== DUCK (0:Yellow 1:WhiteCall 2:Mallard 3:Pink) ====================
    private static void DrawDuck(Graphics g, int variant, CatAction action, int tick, float cx, float baseY, int dir, float gx, float gy, bool isLight)
    {
        var (bodyCol, headCol, beakCol, outline, whiteRing) = variant switch
        {
            1 => (Color.FromArgb(252, 252, 254), Color.FromArgb(252, 252, 254), Color.FromArgb(255, 152, 62), Color.FromArgb(148, 152, 165), false), // White Call Duck
            2 => (Color.FromArgb(182, 142, 102), Color.FromArgb(46, 138, 86), Color.FromArgb(245, 195, 58), Color.FromArgb(88, 62, 42), true),       // Mallard
            3 => (Color.FromArgb(255, 185, 208), Color.FromArgb(255, 185, 208), Color.FromArgb(255, 212, 95), Color.FromArgb(182, 102, 128), false), // Pink Duck
            _ => (Color.FromArgb(255, 224, 78), Color.FromArgb(255, 224, 78), Color.FromArgb(255, 138, 42), Color.FromArgb(168, 118, 22), false)     // Yellow Duck
        };

        bool walking = action == CatAction.Walking;
        bool happy = action == CatAction.HappyPet;
        bool wiggle = action == CatAction.BellyRoll;
        bool sleeping = action == CatAction.Sleeping;
        bool eatBread = action == CatAction.EatingFish;
        bool eatCorn = action == CatAction.EatingCan;
        bool splash = action == CatAction.PlayingYarn;
        bool quack = action == CatAction.PlayingFeather;

        float bob = (walking || splash) ? (tick % 2 == 0 ? -2.0f : 0f) : (happy ? (tick % 2 == 0 ? -1.8f : 0f) : 0f);

        var st = g.Save();
        if (wiggle)
        {
            g.TranslateTransform(cx, baseY - 10f);
            g.RotateTransform(tick % 2 == 0 ? -12f : 12f);
            g.TranslateTransform(-cx, -(baseY - 10f));
        }

        using (var fB = new SolidBrush(beakCol))
        {
            float step = walking ? (tick % 2 == 0 ? 1.8f : -1.8f) : 0f;
            g.FillEllipse(fB, cx - 7.5f + step, baseY - 3.2f, 5.5f, 3.0f);
            g.FillEllipse(fB, cx + 2.0f - step, baseY - 3.2f, 5.5f, 3.0f);
        }

        float headTop = sleeping ? baseY - 22f : baseY - 27f + bob;
        using (var pen = new Pen(Color.FromArgb(155, outline), 1.0f))
        {
            Clay3D.FillSphere(g, new RectangleF(cx - 12f, baseY - 15f + bob * 0.4f, 24f, 13.5f), bodyCol, gloss: false);
            g.DrawEllipse(pen, cx - 12f, baseY - 15f + bob * 0.4f, 24f, 13.5f);
            float flap = (splash || happy || wiggle) && tick % 2 == 0 ? -5.5f : 0f;
            Clay3D.FillSphere(g, new RectangleF(cx - 15f, baseY - 12.5f + flap, 6f, 7f), bodyCol, gloss: false); g.DrawEllipse(pen, cx - 15f, baseY - 12.5f + flap, 6f, 7f);
            Clay3D.FillSphere(g, new RectangleF(cx + 9f, baseY - 12.5f + flap, 6f, 7f), bodyCol, gloss: false); g.DrawEllipse(pen, cx + 9f, baseY - 12.5f + flap, 6f, 7f);

            if (whiteRing)
            {
                using var wr = new Pen(Color.White, 2.2f);
                g.DrawLine(wr, cx - 6f, headTop + 14.5f, cx + 6f, headTop + 14.5f);
            }
            Clay3D.FillSphere(g, new RectangleF(cx - 9.5f, headTop, 19f, 16.5f), headCol, gloss: true); g.DrawEllipse(pen, cx - 9.5f, headTop, 19f, 16.5f);
            DrawSimpleEyes(g, cx, headTop + 6.8f, variant == 2 ? Color.FromArgb(245, 245, 240) : Color.FromArgb(40, 32, 22), happy || wiggle, sleeping, gx, gy);

            using var bkP = new Pen(Color.FromArgb(155, 82, 18), 0.9f);
            float billH = (quack && tick % 2 == 0) ? 6.2f : 4.4f;
            Clay3D.FillSphere(g, new RectangleF(cx - 4.5f, headTop + 9.2f, 9f, billH), beakCol, gloss: true); g.DrawEllipse(bkP, cx - 4.5f, headTop + 9.2f, 9f, billH);
        }
        g.Restore(st);

        if (splash)
        {
            using var drop = new SolidBrush(Color.FromArgb(105, 195, 255));
            float dy = (tick % 3) * 3f;
            g.FillEllipse(drop, cx - 19f, baseY - 8f - dy, 3.5f, 4.5f); g.FillEllipse(drop, cx + 16f, baseY - 10f - dy, 3.5f, 4.5f);
        }
        else if (quack)
        {
            using var mf = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            using var mb = new SolidBrush(Color.FromArgb(255, 195, 75));
            g.DrawString("♪", mf, mb, cx + 12f, headTop - 3f - (tick % 4));
        }
        if (happy || wiggle || eatCorn) DrawHeart(g, cx + 12f, headTop - 1f - (tick % 4), 4.0f, Color.FromArgb(255, 105, 145));
        if (sleeping) DrawZzz(g, cx + 10f, headTop - 2f, tick, isLight);
        if (eatBread)
        {
            using var crumb = new SolidBrush(Color.FromArgb(235, 185, 105));
            g.FillEllipse(crumb, cx - 15f, baseY - 3.5f, 3.5f, 2.8f); g.FillEllipse(crumb, cx - 11f, baseY - 2.8f, 3.0f, 2.4f);
        }
        else if (eatCorn)
        {
            using var corn = new SolidBrush(Color.FromArgb(255, 220, 55));
            g.FillEllipse(corn, cx - 16f, baseY - 4f, 3.2f, 3.2f); g.FillEllipse(corn, cx - 12.5f, baseY - 4f, 3.2f, 3.2f); g.FillEllipse(corn, cx - 14f, baseY - 6.5f, 3.2f, 3.2f);
        }
    }

    // ==================== PLANT (0:PinkFlower 1:Sunflower 2:Cactus 3:Succulent) ====================
    private static void DrawPlant(Graphics g, int variant, CatAction action, int tick, float cx, float baseY, bool isLight, double hunger)
    {
        bool watered = action is CatAction.EatingFish or CatAction.HappyPet;
        bool fertilized = action == CatAction.EatingCan;
        bool sunny = action == CatAction.PlayingYarn;
        bool polished = action == CatAction.PlayingFeather;
        bool danceBloom = action == CatAction.BellyRoll;
        bool bloomed = fertilized || danceBloom || hunger >= 65.0;
        bool thirsty = hunger < 25.0;

        float sway = thirsty ? 2.5f : (danceBloom ? (float)Math.Sin(tick * 1.4) * 4.5f : (float)Math.Sin(tick * 0.6) * (watered || sunny ? 3.0f : 1.2f));

        var st = g.Save();
        if (danceBloom)
        {
            g.TranslateTransform(cx, baseY);
            g.RotateTransform(tick % 2 == 0 ? -7f : 7f);
            g.TranslateTransform(-cx, -baseY);
        }

        // Terracotta pot (variant 3 uses pastel ceramic pot)
        var potCol = variant == 3 ? Color.FromArgb(238, 228, 215) : Color.FromArgb(214, 118, 76);
        var rimCol = variant == 3 ? Color.FromArgb(250, 244, 236) : Color.FromArgb(230, 136, 92);
        var potOut = variant == 3 ? Color.FromArgb(148, 136, 122) : Color.FromArgb(138, 66, 38);

        var potPts = new[] { new PointF(cx - 10f, baseY - 12f), new PointF(cx + 10f, baseY - 12f), new PointF(cx + 7.5f, baseY), new PointF(cx - 7.5f, baseY) };
        using (var potB = new LinearGradientBrush(new RectangleF(cx - 12f, baseY - 15f, 24f, 16f), Clay3D.Lighten(potCol, 0.22f), Clay3D.Darken(potCol, 0.22f), 0f))
        using (var rimB = new LinearGradientBrush(new RectangleF(cx - 12f, baseY - 15f, 24f, 5f), Clay3D.Lighten(rimCol, 0.25f), Clay3D.Darken(rimCol, 0.18f), 0f))
        using (var potP = new Pen(Color.FromArgb(165, potOut), 1.0f))
        {
            g.FillPolygon(potB, potPts); g.DrawPolygon(potP, potPts);
            g.FillRectangle(rimB, cx - 11.5f, baseY - 15f, 23f, 3.8f); g.DrawRectangle(potP, cx - 11.5f, baseY - 15f, 23f, 3.8f);
            using var faceB = new SolidBrush(Color.FromArgb(75, 40, 28));
            g.FillEllipse(faceB, cx - 4.2f, baseY - 8.5f, 2.0f, 2.0f); g.FillEllipse(faceB, cx + 2.2f, baseY - 8.5f, 2.0f, 2.0f);
            using var sp = new Pen(Color.FromArgb(75, 40, 28), 0.95f);
            if (thirsty) g.DrawArc(sp, cx - 2.5f, baseY - 5.0f, 5f, 3f, 200, 140);
            else g.DrawArc(sp, cx - 2.5f, baseY - 7.0f, 5f, 3.5f, 15, 150);
        }

        var leafCol = thirsty ? Color.FromArgb(158, 185, 95) : (variant == 3 ? Color.FromArgb(118, 198, 165) : Color.FromArgb(92, 205, 108));
        var leafOut = variant == 3 ? Color.FromArgb(52, 118, 95) : Color.FromArgb(46, 122, 58);

        if (variant == 2)
        {
            // Cute round blooming cactus!
            using var cacB = new SolidBrush(leafCol);
            using var cacP = new Pen(leafOut, 1.2f);
            g.FillEllipse(cacB, cx - 8.5f + sway * 0.3f, baseY - 31f, 17f, 18f);
            g.DrawEllipse(cacP, cx - 8.5f + sway * 0.3f, baseY - 31f, 17f, 18f);
            // Tiny arm
            g.FillEllipse(cacB, cx + 6f + sway * 0.3f, baseY - 25f, 6.5f, 8.5f);
            g.DrawEllipse(cacP, cx + 6f + sway * 0.3f, baseY - 25f, 6.5f, 8.5f);
            // Flower on top
            using var flB = new SolidBrush(Color.FromArgb(255, 122, 165));
            g.FillEllipse(flB, cx - 3.5f + sway * 0.4f, baseY - 34f, 7f, 5.5f);
        }
        else if (variant == 3)
        {
            // Rosette succulent!
            using var sucB = new SolidBrush(leafCol);
            using var sucIn = new SolidBrush(Color.FromArgb(158, 228, 192));
            using var sucP = new Pen(leafOut, 1.05f);
            for (int i = 0; i < 6; i++)
            {
                double a = i * Math.PI / 3.0 + sway * 0.05;
                float lx = cx + (float)Math.Cos(a) * 6.5f;
                float ly = baseY - 21f + (float)Math.Sin(a) * 4.5f;
                g.FillEllipse(sucB, lx - 4.8f, ly - 3.8f, 9.6f, 7.6f);
                g.DrawEllipse(sucP, lx - 4.8f, ly - 3.8f, 9.6f, 7.6f);
            }
            g.FillEllipse(sucIn, cx - 4.5f, baseY - 24.5f, 9f, 7.5f);
            g.DrawEllipse(sucP, cx - 4.5f, baseY - 24.5f, 9f, 7.5f);
        }
        else
        {
            // Stem + leaves + flower (0: pink flower, 1: sunflower)
            float topX = cx + sway;
            float topY = thirsty ? baseY - 23f : baseY - 28f;
            using (var stemP = new Pen(leafOut, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var leafB = new SolidBrush(leafCol))
            using (var leafP = new Pen(leafOut, 1.1f))
            {
                g.DrawBezier(stemP, cx, baseY - 15f, cx, baseY - 21f, topX, baseY - 24f, topX, topY);
                g.FillEllipse(leafB, cx - 12f + sway * 0.5f, baseY - 24f, 11f, 6f); g.DrawEllipse(leafP, cx - 12f + sway * 0.5f, baseY - 24f, 11f, 6f);
                g.FillEllipse(leafB, cx + 1f + sway * 0.5f, baseY - 25f, 11f, 6f); g.DrawEllipse(leafP, cx + 1f + sway * 0.5f, baseY - 25f, 11f, 6f);
            }
            if ((bloomed || variant == 1) && !thirsty)
            {
                var petalCol = variant == 1 ? Color.FromArgb(255, 212, 48) : (danceBloom ? Color.FromArgb(185, 135, 255) : Color.FromArgb(255, 148, 182));
                var centerCol = variant == 1 ? Color.FromArgb(118, 68, 32) : Color.FromArgb(255, 222, 85);
                using var petalB = new SolidBrush(petalCol);
                using var centerB = new SolidBrush(centerCol);
                int petals = variant == 1 ? 8 : 5;
                float flowerR = (fertilized || danceBloom || variant == 1) ? 4.6f : 3.6f;
                for (int i = 0; i < petals; i++)
                {
                    double a = i * Math.PI * 2.0 / petals + tick * 0.10;
                    float px = topX + (float)Math.Cos(a) * flowerR;
                    float py = topY + (float)Math.Sin(a) * flowerR;
                    g.FillEllipse(petalB, px - 2.6f, py - 2.6f, 5.2f, 5.2f);
                }
                g.FillEllipse(centerB, topX - 3.0f, topY - 3.0f, 6.0f, 6.0f);
            }
        }
        g.Restore(st);

        if (watered)
        {
            using var dropB = new SolidBrush(Color.FromArgb(95, 195, 255));
            float dy = (tick % 4) * 3.2f;
            g.FillEllipse(dropB, cx - 10f, baseY - 34f + dy, 3.2f, 4.4f); g.FillEllipse(dropB, cx + 8f, baseY - 31f + dy, 3.0f, 4.0f);
        }
        else if (sunny) DrawSun(g, cx + 14f, baseY - 31f, tick);
        else if (polished || fertilized)
        {
            DrawSparkle(g, cx - 12f, baseY - 28f - (tick % 3), 4.0f, Color.FromArgb(255, 230, 110));
            DrawSparkle(g, cx + 13f, baseY - 22f - ((tick + 1) % 3), 3.4f, Color.FromArgb(255, 250, 195));
        }
        if (danceBloom) DrawHeart(g, cx + 13f, baseY - 30f - (tick % 4), 4.0f, Color.FromArgb(255, 115, 155));
    }

    // ==================== Shared Helpers ====================
    private static void DrawSun(Graphics g, float cx, float cy, int tick)
    {
        using var sunB = new SolidBrush(Color.FromArgb(255, 215, 65));
        using var rayP = new Pen(Color.FromArgb(255, 195, 50), 1.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.FillEllipse(sunB, cx - 3.8f, cy - 3.8f, 7.6f, 7.6f);
        for (int i = 0; i < 6; i++)
        {
            double a = i * Math.PI / 3.0 + tick * 0.2;
            g.DrawLine(rayP, cx + (float)Math.Cos(a) * 5.0f, cy + (float)Math.Sin(a) * 5.0f,
                             cx + (float)Math.Cos(a) * 7.2f, cy + (float)Math.Sin(a) * 7.2f);
        }
    }

    private static void DrawSparkle(Graphics g, float cx, float cy, float r, Color col)
    {
        using var p = new Pen(col, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(p, cx - r, cy, cx + r, cy);
        g.DrawLine(p, cx, cy - r, cx, cy + r);
    }

    private static void DrawSimpleEyes(Graphics g, float cx, float eyeY, Color eyeCol, bool happy, bool sleeping, float gx, float gy)
    {
        if (happy)
        {
            using var ep = new Pen(eyeCol, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(ep, cx - 6.6f, eyeY - 1.5f, 4.0f, 3.2f, 195, 150);
            g.DrawArc(ep, cx + 2.6f, eyeY - 1.5f, 4.0f, 3.2f, 195, 150);
        }
        else if (sleeping)
        {
            using var ep = new Pen(eyeCol, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(ep, cx - 6.5f, eyeY - 0.8f, 3.8f, 2.6f, 15, 150);
            g.DrawArc(ep, cx + 2.7f, eyeY - 0.8f, 3.8f, 2.6f, 15, 150);
        }
        else
        {
            Clay3D.DrawGlossyEye(g, cx - 6.0f + gx * 0.9f, eyeY - 1.8f + gy * 0.7f, 3.6f, 4.0f, eyeCol);
            Clay3D.DrawGlossyEye(g, cx + 2.6f + gx * 0.9f, eyeY - 1.8f + gy * 0.7f, 3.6f, 4.0f, eyeCol);
        }
    }

    private static void DrawTriEar(Graphics g, float x1, float y1, float tx, float ty, float x2, float y2, Color outer, Color inner, Color outline)
    {
        var pts = new[] { new PointF(x1, y1), new PointF(tx, ty), new PointF(x2, y2) };
        using var b = new SolidBrush(outer);
        using var p = new Pen(outline, 1.15f) { LineJoin = LineJoin.Round };
        g.FillPolygon(b, pts); g.DrawPolygon(p, pts);
        float mx = (x1 + x2 + tx) / 3f, my = (y1 + y2 + ty) / 3f;
        var inPts = new[] { new PointF((x1 + mx) / 2f, (y1 + my) / 2f), new PointF((tx + mx) / 2f, (ty + my) / 2f), new PointF((x2 + mx) / 2f, (y2 + my) / 2f) };
        using var ib = new SolidBrush(inner);
        g.FillPolygon(ib, inPts);
    }

    private static void DrawHeart(Graphics g, float cx, float cy, float size, Color color)
    {
        using var b = new SolidBrush(color);
        float r = size * 0.55f;
        g.FillEllipse(b, cx - size * 0.55f, cy - r * 0.7f, r * 1.1f, r * 1.1f);
        g.FillEllipse(b, cx, cy - r * 0.7f, r * 1.1f, r * 1.1f);
        g.FillPolygon(b, new[] { new PointF(cx - size * 0.52f, cy + r * 0.05f), new PointF(cx + size * 0.58f, cy + r * 0.05f), new PointF(cx + 0.03f, cy + size * 0.85f) });
    }

    private static void DrawZzz(Graphics g, float x, float y, int tick, bool isLight)
    {
        using var f = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        using var b = new SolidBrush(isLight ? Color.FromArgb(200, 90, 110, 165) : Color.FromArgb(215, 165, 205, 255));
        float off = ((tick / 3) % 4) * 1.3f;
        g.DrawString((tick / 3) % 2 == 0 ? "z" : "Z", f, b, x, y - off);
    }
}

internal static class Clay3D
{
    public static Color Lighten(Color c, float amount)
    {
        int r = (int)MathEx.Clamp(c.R + (255 - c.R) * amount, 0, 255);
        int g = (int)MathEx.Clamp(c.G + (255 - c.G) * amount, 0, 255);
        int b = (int)MathEx.Clamp(c.B + (255 - c.B) * amount, 0, 255);
        return Color.FromArgb(c.A, r, g, b);
    }

    public static Color Darken(Color c, float amount)
    {
        int r = (int)MathEx.Clamp(c.R * (1f - amount), 0, 255);
        int g = (int)MathEx.Clamp(c.G * (1f - amount), 0, 255);
        int b = (int)MathEx.Clamp(c.B * (1f - amount), 0, 255);
        return Color.FromArgb(c.A, r, g, b);
    }

    public static void DrawGroundShadow(Graphics g, float cx, float baseY, float w, float h)
    {
        var rect = new RectangleF(cx - w / 2f, baseY - h / 2f, w, h);
        using var path = new GraphicsPath();
        path.AddEllipse(rect);
        using var pgb = new PathGradientBrush(path)
        {
            CenterColor = Color.FromArgb(88, 0, 0, 0),
            SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) }
        };
        g.FillPath(pgb, path);
    }

    public static void FillSphere(Graphics g, RectangleF rect, Color baseColor, bool gloss = true)
    {
        if (rect.Width <= 1f || rect.Height <= 1f) return;
        using var path = new GraphicsPath();
        path.AddEllipse(rect);
        FillPathSphere(g, path, rect, baseColor, gloss);
    }

    public static void FillPathSphere(Graphics g, GraphicsPath path, RectangleF bounds, Color baseColor, bool gloss = true)
    {
        using (var pgb = new PathGradientBrush(path))
        {
            pgb.CenterPoint = new PointF(bounds.Left + bounds.Width * 0.34f, bounds.Top + bounds.Height * 0.26f);
            pgb.CenterColor = Lighten(baseColor, 0.34f);
            pgb.SurroundColors = new[] { Darken(baseColor, 0.22f) };
            pgb.FocusScales = new PointF(0.22f, 0.22f);
            g.FillPath(pgb, path);
        }

        if (gloss && bounds.Width >= 10f && bounds.Height >= 8f)
        {
            // Soft top-left clay figurine specular highlight
            var spec = new RectangleF(
                bounds.Left + bounds.Width * 0.22f,
                bounds.Top + bounds.Height * 0.11f,
                bounds.Width * 0.34f,
                bounds.Height * 0.20f);
            using var specB = new SolidBrush(Color.FromArgb(72, 255, 255, 255));
            g.FillEllipse(specB, spec);
        }
    }

    public static void DrawGlossyEye(Graphics g, float x, float y, float w, float h, Color irisColor)
    {
        var rect = new RectangleF(x, y, w, h);
        using (var p = new GraphicsPath())
        {
            p.AddEllipse(rect);
            using var pgb = new PathGradientBrush(p)
            {
                CenterPoint = new PointF(x + w * 0.5f, y + h * 0.65f),
                CenterColor = Lighten(irisColor, 0.25f),
                SurroundColors = new[] { Darken(irisColor, 0.25f) }
            };
            g.FillPath(pgb, p);
        }
        // Main top-left specular catchlight + tiny bottom rim sparkle
        using var wb = new SolidBrush(Color.FromArgb(240, 255, 255, 255));
        g.FillEllipse(wb, x + w * 0.18f, y + h * 0.14f, w * 0.38f, h * 0.36f);
        using var wb2 = new SolidBrush(Color.FromArgb(130, 255, 255, 255));
        g.FillEllipse(wb2, x + w * 0.55f, y + h * 0.64f, w * 0.22f, h * 0.20f);
    }
}
