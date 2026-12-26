using System.Text.RegularExpressions;
using SkiaSharp;

namespace AbuCleaner.App;

/// <summary>
/// Der Lichtraum hinter der ganzen App und der Lichtspeicher, dieselbe Rechnung wie in der Mac-Fassung, hier in der Sprache von Skia.
/// Koordinaten in Punkten, oben links beginnend. `n` ist überall der Anteil Nacht: 1 in der Seitenleiste, 0 im Tag. `pane` ist dasselbe für die Bühne.
/// Raum und Gefäß sind getrennt, damit der Grafiktreiber beides schnell übersetzt.
/// </summary>
internal static partial class LightShader
{
    private const string Shared = """
        float sq(float x) { return x * x; }
        float hash(float2 p) { p = fract(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
        float noise(float2 p) {
            float2 i = floor(p); float2 f = p - i; f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
            return mix(mix(hash(i), hash(i + float2(1, 0)), f.x), mix(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
        }
        float cloud(float2 p) {
            float sum = 0; float size = 0.55;
            for (int i = 0; i < 3; i++) { sum += noise(p) * size; p = float2x2(1.6, 1.2, -1.2, 1.6) * p + 3.7; size *= 0.45; }
            return sum;
        }
        float stars(float2 p, float cell, float time, float density) {
            float2 id = floor(p / cell); float2 at = p - (id + 0.5) * cell;
            float seed = hash(id + 7.1);
            float2 shift = (float2(hash(id + 1.3), hash(id + 9.7)) - 0.5) * cell * 0.7;
            float size = 0.55 + 0.75 * hash(id + 4.4);
            return seed > density ? 0.0 : exp(-dot(at - shift, at - shift) / (size * size)) * (0.55 + 0.45 * sin(time * (0.5 + seed * 9.0) + seed * 90.0));
        }
        float glassEdge(float2 p, float4 box) {
            float r = min(16.0, min(box.z, box.w)); float2 inset = abs(p - box.xy) - (box.zw - r);
            return length(max(inset, 0.0)) + min(max(inset.x, inset.y), 0.0) - r;
        }
        """;

    private const string VesselSource = """
        uniform float4 box; uniform float4 form; uniform float4 more; uniform float4 layer[28];
        half4 main(float2 p) {
            float time = more.x; float near = more.y * exp(-dot(p - more.zw, p - more.zw) / 42000.0);
            float d = glassEdge(p, box); float cover = smoothstep(0.7, -0.7, d) * form.x;
            float2 q = p - box.xy; float height = 2.0 * box.w; float y = q.y + box.w; float open = form.y; float unrest = form.w;
            float reach = 12.0 + 14.0 * unrest; float hold = smoothstep(0.0, reach, height - y) * mix(smoothstep(0.0, reach, y), 1.0, open);
            float wave = (sin(p.x * 0.052 + time * 1.25) + 0.55 * sin(p.x * 0.097 - time * 0.9 + 1.7) + 0.3 * sin(p.x * 0.019 + time * 0.5)) * (1.3 + 0.9 * near + 3.4 * unrest) * hold;
            float at = y - wave; float top = form.z > 0.5 ? layer[0].x * height : height;

            // Freier Platz: Nachthimmel
            float3 c = mix(rgb(0x090B28), rgb(0x20256B), smoothstep(0.0, 1.0, y / height));
            c += rgb(0xDDE4FF) * stars(p + 11.0, 23.0, time, 0.42) * 0.75 * open;
            float sunSize = clamp(min(box.z, box.w) * 0.22, 9.0, 18.0); float full = open * smoothstep(0.12, 0.04, top / height);
            float away = length(float2(q.x, y - top - 1.5 * sin(time * 0.8)));
            float3 warm = mix(rgb(0xFFB56B), rgb(0xFF6A4A), full);
            c += open * (rgb(0x6C78FF) * exp(-max(top - y, 0.0) / 44.0) * 0.34 + warm * exp(-away / (sunSize * 1.7)) * 0.85);
            c = mix(c, mix(rgb(0xFFF6E2), rgb(0xFFD9C2), full), open * smoothstep(0.8, -0.8, away - sunSize) * step(at, top));

            // Belegt: Schichten aus Licht, durch die weiche Schlieren ziehen
            float2 drift = float2(p.x * 0.011 + time * 0.03, at * 0.017 - time * 0.02); drift += 0.9 * float2(noise(drift * 1.7 + 4.0), noise(drift * 1.7 - time * 0.05));
            float silk = sq(1.0 - abs(2.0 * fract(cloud(drift) * 1.7) - 1.0));
            for (int i = 0; i < 14; i++) {
                float4 span = layer[2 * i]; float a = span.x * height; float b = span.y * height; float thick = b - a;
                if (float(i) < form.z && thick >= 0.05) {
                    float seam = min(0.9, thick * 0.16); float inside = smoothstep(a + seam - 0.7, a + seam + 0.7, at) * (1.0 - smoothstep(b - seam - 0.7, b - seam + 0.7, at));
                    float depth = clamp((at - a) / thick, 0.0, 1.0);
                    float3 body = span.w > 1.5 ? mix(rgb(0xFFD79E), rgb(0xF0956A), depth) : span.w > 0.5 ? mix(rgb(0x6F7CF6), rgb(0x27AFB4), depth) : layer[2 * i + 1].xyz;
                    body *= 1.02 - 0.2 * depth;
                    // Oben fängt jede Schicht das Licht ein
                    body += (0.35 * body + 0.12) * exp(-max(at - a - seam, 0.0) / 9.0) * smoothstep(8.0, 30.0, thick);
                    body += float3(1) * exp(-max(at - a - seam, 0.0) / 1.5) * 0.26 * smoothstep(2.0, 8.0, thick);
                    body *= 0.95 + 0.11 * silk;
                    body = mix(body * 0.5 + rgb(0x14173F) * 0.3, body, span.z);
                    c = mix(c, body, inside);
                    // Der Ausschnitt, um den es gerade geht, strahlt über seinen Rand
                    if (span.w > 1.5) c += (1.0 - inside) * rgb(0xFFC98A) * exp(-max(max(a - at, at - b), 0.0) / 7.0) * 0.34;
                }
            }
            // Spiegelung der Sonne und heller Wasserspiegel
            float under = max(at - top, 0.0); float path = exp(-sq(q.x / (sunSize * (0.75 + under * 0.012)))) * exp(-under / 52.0) * smoothstep(-0.5, 1.5, at - top);
            c += open * warm * path * (0.2 + 0.55 * smoothstep(0.45, 0.8, noise(float2(p.x * 0.05, at * 0.3 - time * 1.1))));
            c += open * step(0.5, form.z) * mix(rgb(0xBFD0FF), warm, exp(-abs(q.x) / (sunSize * 2.0))) * exp(-abs(at - top) / 1.3) * 0.75;

            // Glas
            float light = smoothstep(box.w, -box.w, q.y);
            c += rgb(0xC9D2FF) * (exp(-abs(d + 1.0)) * (0.22 + 0.4 * light) + exp(d / 9.0) * 0.07);
            c += float3(1) * exp(-sq((q.x + box.z - 9.0) / 2.6)) * smoothstep(box.w - 12.0, box.w - 34.0, abs(q.y)) * 0.075;
            c += (hash(p * 1.7 + fract(time) * 61.0) - 0.5) * 2.2 / 255.0;
            return half4(half3(clamp(c, 0.0, 1.0) * cover), half(cover));
        }
        """;

    private const string RoomSource = """
        uniform float4 room; uniform float4 shore; uniform float4 pointer; uniform float4 pulse; uniform float4 core; uniform float4 extra; uniform float4 words; uniform float4 stage;
        uniform float4 box[2]; uniform float4 form[2]; uniform float4 beam;
        float merge(float a, float b, float k) { float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * 0.25; }
        /// Begrenzt die Helligkeit, damit Schrift davor zu jedem Zeitpunkt lesbar bleibt.
        float3 calm(float3 c, float limit) {
            float l = dot(c, float3(0.2126, 0.7152, 0.0722));
            return c * min(1.0, (limit + max(l - limit, 0.0) * 0.12) / max(l, 0.001));
        }
        half4 main(float2 p) {
            float2 size = room.xy; float time = room.z; float dark = room.w; float energy = shore.w;
            float edge = shore.x; float shown = shore.y; float sun = shore.z;

            // Lichtwelle vom angeklickten Bereich aus
            float age = pulse.z; float away = distance(p, pulse.xy); float front = age * 1250.0;
            float wave = pulse.w * exp(-sq((away - front) / 110.0)) * exp(-age * 2.6);
            float swell = pulse.w * exp(-sq((abs(p.y - pulse.y) - age * 520.0) / 80.0)) * exp(-age * 3.2);

            // Horizont: Seitenleiste und Scheibe um den Lichtkern verschmelzen wie Flüssigkeit
            float sway = 6.0 * sin(p.y * 0.0105 + time * 0.32) + 4.0 * sin(p.y * 0.021 - time * 0.47);
            float d = p.x - edge - sway - 15.0 * swell - 9.0 * exp(-sq((p.y - sun) / 58.0));
            float2 toCore = p - core.xy; float reach = length(toCore); float angle = atan(toCore.y, toCore.x + 0.0001);
            float disc = extra.x;
            float round = reach - disc - 1.6 * sin(angle * 2.0 + time * 0.7) - 1.1 * sin(angle * 3.0 - time * 0.9);
            float isDisc = disc > 1.0 ? smoothstep(60.0, 0.0, round - d) : 0.0;
            if (disc > 1.0) d = merge(d, round, 46.0);
            float soft = mix(62.0, 13.0, isDisc);
            float n = smoothstep(soft * 1.05, -soft * mix(0.52, 1.0, isDisc), d);
            // Bühne: ein Fenster in die Nacht mit klarem Rand
            float2 inset = abs(p - stage.xy) - (stage.zw - 26.0);
            float frame = length(max(inset, 0.0)) + min(max(inset.x, inset.y), 0.0) - 26.0;
            float pane = shown * smoothstep(0.7, -0.7, frame);

            // Schleier, die sich langsam falten
            float2 q = p / 470.0;
            float2 bend = float2(cloud(q + float2(time * 0.021, 3.0)), cloud(q + float2(8.0, -time * 0.018)));
            float fold = cloud(q * 1.15 + 2.1 * bend + time * 0.014);
            float silk = pow(1.0 - abs(2.0 * fract(fold * 2.2 + bend.x) - 1.0), 2.6);
            float shade = pow(abs(2.0 * fract(fold * 2.2 + bend.x + 0.2) - 1.0), 3.0);

            float near = pointer.z * exp(-dot(p - pointer.xy, p - pointer.xy) / 42000.0);
            float dawn = exp(-sq((p.y - sun) / 150.0) - sq((p.x - edge) / 230.0));

            // Nacht
            float3 night = mix(rgb(0x22268A), rgb(0x0B0C2E), smoothstep(-0.05, 0.9, p.y / size.y * 0.75 + p.x / size.x * 0.35));
            night = mix(night, night * 0.62, dark * 0.75);
            night += rgb(0x5B62FF) * smoothstep(0.42, 0.86, fold) * 0.62;
            night += rgb(0x18C8C0) * smoothstep(0.46, 0.8, bend.y) * smoothstep(0.3, 0.7, fold) * 0.36;
            night += rgb(0x9A4DFF) * smoothstep(0.5, 0.82, bend.x) * 0.26;
            night += rgb(0x9FB0FF) * silk * 0.055;
            night += rgb(0x6C78FF) * near * 0.2;

            // Umlaufbahnen und Strahlen um den Lichtkern
            float on = core.w * smoothstep(edge + 18.0, edge + 44.0, p.x); float scale = max(core.z, 1.0); float r = reach / scale; float3 spark = float3(0);
            if (on > 0.01) {
                float glow = exp(-r * 1.05) * (1.0 - 0.72 * isDisc); float2 way = toCore / max(reach, 0.001);
                night += on * (rgb(0xFFB56B) * exp(-r * 1.9) * 0.75 + rgb(0x7A6BFF) * glow * 0.75 + rgb(0x2AD8CF) * exp(-r * 0.62) * 0.12);
                float rays = noise(way * 3.4 + time * 0.09) * noise(way * 8.1 - time * 0.07);
                night += on * mix(rgb(0xB4ACFF), rgb(0x6E66FF), isDisc) * smoothstep(0.18, 0.75, rays) * exp(-r * 0.55) * (0.28 + 0.35 * energy) * (1.0 - 0.35 * isDisc);
                for (int i = 0; i < 4; i++) {
                    float k = float(i); float tilt = -0.42 + 0.17 * k; float c = cos(tilt); float s = sin(tilt);
                    float2 o = float2x2(c, -s, s, c) * toCore; o.y *= 2.5 - 0.16 * k;
                    float radius = scale * (2.55 + 0.95 * k); float off = abs(length(o) - radius);
                    float turn = atan(o.y, o.x + 0.0001) - time * (0.34 - 0.05 * k) * (1.0 + 2.2 * energy) - k * 1.9;
                    float lap = fract(-turn / 6.28318); float tail = pow(lap, 7.0) * smoothstep(1.0, 0.985, lap);
                    night += on * rgb(0x9DB0FF) * exp(-off * 0.9) * 0.13;
                    spark += on * mix(rgb(0x59E8DC), rgb(0xFFE2B0), tail) * exp(-off * (0.75 - 0.35 * tail)) * tail * 0.95;
                }
                float depth = log(r + 0.25); float twist = 1.5 * depth + time * 0.35;
                float2 spun = float2x2(cos(twist), -sin(twist), sin(twist), cos(twist)) * way;
                float flow = noise(spun * 5.5 + (depth * 2.4 + time * 1.5) * float2(0.8, 0.6)) * 0.65 + noise(spun * 13.0 + (depth * 3.4 + time * 2.4) * float2(0.6, 0.8)) * 0.35;
                night += on * energy * mix(rgb(0x6A78FF), rgb(0x3FE6D8), noise(spun * 2.0 + time * 0.4)) * smoothstep(0.42, 0.9, flow) * exp(-r * 0.4) * 0.55;
                night += on * extra.y * rgb(0xFFE4BE) * exp(-sq((r - extra.z * 7.0) / 0.8)) * exp(-extra.z * 2.2) * 0.55 * smoothstep(0.0, 0.15, extra.z);
            }
            // Lichtspeicher auf der Bühne: Rundherum steht Schrift, dort bleibt es ruhig
            float sea = max(form[0].x, form[1].x) * pane;
            for (int k = 0; k < 2; k++) { if (form[k].x > 0.01) night += rgb(0x6A74FF) * exp(-max(glassEdge(p, box[k]), 0.0) / 16.0) * 0.2 * form[k].x; }
            float2 side = toCore / scale;
            float beside = on * words.x * smoothstep(0.6, 2.3, side.x) * smoothstep(5.0, 1.6, abs(side.y));
            float below = on * words.y * smoothstep(0.7, 1.5, side.y) * smoothstep(3.4, 1.2, abs(side.x));
            float strip = smoothstep(edge + 190.0, edge - 50.0, p.x); float above = shown * words.y * smoothstep(66.0, 38.0, p.y - stage.y + stage.w);
            float text = max(max(max(strip, above), max(beside, below)), sea);
            float open = (1.0 - sea) * on * exp(-sq(max(r - 1.0, 0.0) / 0.9)) * (1.0 - max(max(below, above), beside * 0.8));
            night = mix(calm(night, mix(mix(0.34, 0.215, text), 0.15, sea)), night, open * (1.0 - smoothstep(edge + 60.0, edge - 50.0, p.x)));
            night += spark * (1.0 - 0.86 * text);
            float dust = stars(p + float2(time * 1.6, 0.0), 34.0, time, 0.34) * 0.75 + stars(p - float2(time * 0.7, time * 0.4), 61.0, time * 0.7, 0.4);
            night += rgb(0xDDE4FF) * dust * (0.42 + 0.6 * near) * (1.0 - 0.6 * text) * (1.0 - 0.45 * sea);
            // Der Lichtkegel öffnet einen Ausschnitt des ganzen Speichers zu seinen Schichten
            float left = box[0].x + box[0].z; float right = box[1].x - box[1].z; float t = (p.x - left) / max(right - left, 1.0);
            if (sea > 0.01 && beam.z > 0.01 && t > 0.0 && t < 1.0) {
                float e = t * t * (3.0 - 2.0 * t); float y0 = mix(beam.x, box[1].y - box[1].w + 10.0, e); float y1 = mix(beam.y, box[1].y + box[1].w - 10.0, e);
                float ray = smoothstep(y0 - 1.0, y0 + 1.0, p.y) * smoothstep(y1 + 1.0, y1 - 1.0, p.y); float across = (p.y - y0) / max(y1 - y0, 1.0);
                float dusty = 0.75 + 0.5 * noise(float2(p.x * 0.03 - time * 0.5, across * 7.0));
                night += beam.z * rgb(0xFFC98A) * ray * dusty * mix(0.62, 0.13, sqrt(t));
            }

            // Tag: Seide aus Perlmutt
            float3 day = rgb(0xEEF0FE);
            day = mix(day, rgb(0xC3C9FF), smoothstep(0.36, 0.74, fold) * 0.5);
            day = mix(day, rgb(0xB2EEEA), smoothstep(0.44, 0.76, bend.y) * 0.44);
            day = mix(day, rgb(0xFFD5BD), smoothstep(0.47, 0.76, bend.x) * 0.42);
            day = mix(day, float3(1), silk * 0.72);
            day -= rgb(0x4A46A0) * shade * 0.06 * float3(0.62, 0.62, 0.25);
            day = mix(day, float3(1), near * 0.4);

            // Tiefe Nacht statt Tag im dunklen Erscheinungsbild
            float3 deep = mix(rgb(0x0C0E2A), rgb(0x05060F), smoothstep(0.0, 1.0, p.y / size.y));
            deep += rgb(0x4048E8) * smoothstep(0.34, 0.86, fold) * 0.22;
            deep += rgb(0x0FA59E) * smoothstep(0.42, 0.84, bend.y) * 0.19;
            deep += rgb(0x8A35D8) * smoothstep(0.44, 0.84, bend.x) * 0.17;
            deep += rgb(0xAAB6FF) * silk * 0.085;
            deep = calm(deep, 0.2);
            deep += rgb(0xDDE4FF) * dust * (0.25 + 0.8 * near) + rgb(0x5B66FF) * near * 0.12;

            // Streulicht am Horizont
            float outside = exp(-max(d, 0.0) / 105.0); float inside = exp(-abs(d) / 52.0);
            float3 warm = mix(rgb(0xA9A6FF), rgb(0xFFBE94), dawn);
            day = mix(day, mix(rgb(0xBDBBFF), rgb(0xFFD0B4), dawn), outside * (0.6 + 0.2 * dawn));
            deep += mix(rgb(0x4C4FE0), rgb(0xC8743E), dawn * 0.8) * outside * (0.34 + 0.14 * dawn);
            night += mix(rgb(0x4A55F0), rgb(0x8A62E8), dawn) * inside * mix(0.4, 0.12, isDisc);

            float3 light = mix(day, deep, dark);
            // Die Bühne wirft Licht auf ihre Umgebung
            light = mix(light, mix(rgb(0xB9B8FF), rgb(0x3C43C8), dark), shown * exp(-max(frame, 0.0) / 26.0) * mix(0.42, 0.3, dark));
            float3 color = mix(light, night, n);
            float middle = 4.0 * n * (1.0 - n);
            color = mix(color, mix(warm, mix(rgb(0x5A60F2), rgb(0xE08A55), dawn), dark), middle * mix(0.62, 0.34, dark));
            float line = exp(-abs(d) / 5.0) * mix(0.1, 0.4, isDisc) + exp(-abs(d) / 26.0) * mix(0.34, 0.2, isDisc);
            color += mix(rgb(0x8FA0FF), rgb(0xFFE3C2), dawn) * line * (0.16 + 0.75 * dawn + 0.9 * swell + 0.35 * isDisc);
            color = mix(color, night, pane);
            float rim = shown * exp(-abs(frame + 1.0) / 1.1); float upper = smoothstep(stage.w, -stage.w, p.y - stage.y);
            color += rgb(0xAEB8FF) * (rim * (0.16 + 0.34 * upper) + pane * exp(min(frame, 0.0) / 16.0) * 0.1);
            color += mix(mix(float3(0.10, 0.08, 0.02), rgb(0x5BE3E0) * 0.32, dark), rgb(0x7FE9E4) * 0.4, max(n, pane)) * wave;

            color += (hash(p * pointer.w + fract(time) * 61.0) - 0.5) * 2.2 / 255.0;
            return half4(half3(clamp(color, 0.0, 1.0)), 1);
        }
        """;

    [GeneratedRegex(@"rgb\(0x([0-9A-F]{6})\)")] private static partial Regex Hex();
    /// <summary>Skia kennt in dieser Sprache keine Bitrechnung, deshalb werden Farben vorher zu Zahlen.</summary>
    private static string Plain(string source) => Hex().Replace(source, match =>
    {
        var value = Convert.ToUInt32(match.Groups[1].Value, 16);
        return FormattableString.Invariant($"float3({(value >> 16) / 255.0:0.#####}, {(value >> 8 & 255) / 255.0:0.#####}, {(value & 255) / 255.0:0.#####})");
    });

    public static string? Problem { get; private set; }
    private static SKRuntimeEffect? Make(string source)
    {
        var effect = SKRuntimeEffect.CreateShader(Plain(Shared + "\n" + source), out var problem);
        if (effect is null) Problem = problem;
        return effect;
    }
    public static readonly SKRuntimeEffect? Room = Make(RoomSource), Vessel = Make(VesselSource);
}
