#version 440

layout(location = 0) in vec2 qt_TexCoord0;
layout(location = 0) out vec4 fragColor;

layout(std140, binding = 0) uniform buf {
    mat4 qt_Matrix;        // offset 0..64
    float qt_Opacity;      // offset 64..68
    float uPhase;          // offset 68..72
    float uIntensity;      // offset 72..76
    float uIsSmooth;       // offset 76..80 (16-byte aligned!)
    vec4 uPrimaryColor;    // offset 80..96
    vec4 uSecondaryColor;  // offset 96..112
    float uContactY;       // offset 112..116
    float uHasFloor;       // offset 116..120
    float uFloorEnabled;   // offset 120..124
    float uHasCrystal;     // offset 124..128 (16-byte aligned!)
    float uDimOpacity;     // offset 128..132
    float uPad1;           // offset 132..136
    float uPad2;           // offset 136..140
    float uPad3;           // offset 140..144
};

layout(binding = 1) uniform sampler2D albedoTex;
layout(binding = 2) uniform sampler2D normalTex;
layout(binding = 3) uniform sampler2D maskTex;

// Evaluates Monet Dual-Tone Crystal Refraction at any UV coordinate in real time on GPU!
vec4 evalCrystalLit(vec2 uv, vec2 lightDir, vec3 pCol, vec3 sCol) {
    vec4 mask = texture(maskTex, uv);
    float alpha = mask.a;
    if (alpha < 0.03) {
        return vec4(0.0);
    }

    vec3 albedo = texture(albedoTex, uv).rgb;
    float L = dot(albedo, vec3(0.299, 0.587, 0.114));
    vec3 N = normalize(texture(normalTex, uv).xyz * 2.0 - 1.0);

    float edgeF = mask.g;
    float specF = mask.b;

    vec2 centered = (uv - vec2(0.50, 0.52)) * 2.25;
    float spatialDot = clamp(dot(centered, lightDir), -1.0, 1.0);
    float normalDot = dot(N.xy, lightDir);

    float spatialW = mix(0.58, 0.78, uIsSmooth);
    float normalW  = 1.0 - spatialW;
    float dir = spatialDot * spatialW + normalDot * normalW;

    float w1 = smoothstep(-0.35, 0.75, dir);
    float w2 = smoothstep(-0.35, 0.75, -dir);
    vec3 tint = (pCol * w1 + sCol * w2) / max(w1 + w2, 0.001);

    // Physical Soft-Light + Optical Screen Glass Transmission directly on 4K albedo luminance
    vec3 lit;
    if (L < 0.5) {
        float t = L * 2.0;
        lit = t * (0.12 + 0.88 * tint);
    } else {
        float t = (L - 0.5) * 2.0;
        lit = mix(tint, vec3(1.0), t * 0.84);
    }

    if (uIsSmooth < 0.5) {
        // FacetedCrystal: preserve crisp silver-white diamond armor on camera-facing facets
        float frontness = clamp((N.z - 0.62) / 0.38, 0.0, 1.0);
        float centerBand = clamp(1.0 - abs(dir) * 2.1, 0.0, 1.0);
        float silverMix = min(0.62, (frontness * 0.36 + centerBand * 0.24) * (0.35 + 0.65 * L));
        silverMix *= (1.0 - edgeF * 0.55);
        lit = mix(lit, vec3(L), silverMix);
    } else {
        // SmoothGlass: soft luminous glass contour glow (zero wireframe outlines!)
        lit = min(vec3(1.0), lit + tint * edgeF * 0.15);
    }

    // White-hot diamond micro-glints on extreme specular ridges aligned with orbiting light
    if (specF > 0.15) {
        float align = 0.5 + 0.5 * clamp(normalDot, -1.0, 1.0);
        float sparkle = clamp(specF * (0.75 + 0.45 * align), 0.0, 0.94);
        lit = mix(lit, vec3(1.0), sparkle);
    }

    return vec4(lit, alpha);
}

void main() {
    vec2 uv = qt_TexCoord0;
    vec3 baseAlbedo = texture(albedoTex, uv).rgb;
    vec2 lightDir = vec2(cos(uPhase), sin(uPhase));
    vec3 pCol = uPrimaryColor.rgb;
    vec3 sCol = uSecondaryColor.rgb;

    if (uHasCrystal < 0.5) {
        // Standard bright photo wallpaper: subtle ambient Monet sheen without distorting photo
        vec2 ambCenter = vec2(0.50, 0.56) + lightDir * vec2(0.08, 0.05);
        float d = length((uv - ambCenter) * vec2(1.0, 1.25));
        float glow = exp(-d * d * 4.5) * clamp(uIntensity, 0.0, 1.5) * 0.22;
        vec3 col = mix(baseAlbedo, baseAlbedo + pCol * glow, 1.0);
        col *= (1.0 - clamp(uDimOpacity, 0.0, 0.70));
        fragColor = vec4(clamp(col, 0.0, 1.0), 1.0) * qt_Opacity;
        return;
    }

    // 1. Live GPU Crystal Sculpture Lighting
    float effStrength = clamp(uIntensity * 0.85, 0.0, 1.0);
    vec4 crystalLit = evalCrystalLit(uv, lightDir, pCol, sCol);
    vec3 color = mix(baseAlbedo, crystalLit.rgb, crystalLit.a * effStrength);

    // Subtle HDR optical bloom radiating from hottest crystal ridges (9-tap lightweight GPU sample)
    if (uIntensity > 0.35) {
        float bloomGain = clamp((uIntensity - 0.35) * 0.28, 0.0, 0.34);
        vec3 bloomAcc = vec3(0.0);
        const vec2 taps[4] = vec2[4](
            vec2( 0.008,  0.005),
            vec2(-0.008,  0.005),
            vec2( 0.008, -0.005),
            vec2(-0.008, -0.005)
        );
        for (int i = 0; i < 4; ++i) {
            vec4 bMask = texture(maskTex, clamp(uv + taps[i], 0.0, 1.0));
            float hot = smoothstep(0.35, 1.0, bMask.b * 0.75 + bMask.g * 0.25) * bMask.a;
            vec2 bc = (uv + taps[i] - vec2(0.50, 0.52)) * 2.25;
            float bd = clamp(dot(bc, lightDir), -1.0, 1.0);
            vec3 bCol = mix(sCol, pCol, smoothstep(-0.6, 0.6, bd));
            bloomAcc += bCol * hot;
        }
        color += bloomAcc * (0.25 * bloomGain);
    }

    // 2. Real-Time Image-Driven Glossy Floor Reflection & Perspective Light Cast (100% GPU!)
    if (uHasFloor > 0.5 && uFloorEnabled > 0.5 && uIntensity > 0.02) {
        float floorTop = max(0.0, uContactY - 0.18);
        if (uv.y >= floorTop) {
            float vProf;
            if (uv.y <= uContactY) {
                float u = (uv.y - floorTop) / max(0.001, uContactY - floorTop);
                vProf = u * u * (3.0 - 2.0 * u) * 0.85;
            } else {
                float d = (uv.y - uContactY) / max(0.001, 1.0 - uContactY);
                vProf = (0.85 + 0.15 * (1.0 - d)) * (1.0 - d * 0.30);
            }

            // Sample actual lit lower sculpture columns above this floor pixel (5-tap horizontal glossy dispersion)
            vec3 castCol = vec3(0.0);
            float castWeight = 0.0;
            for (int k = -2; k <= 2; ++k) {
                float ox = float(k) * 0.026;
                float gw = exp(-float(k * k) * 0.45);
                vec2 sUv1 = clamp(vec2(uv.x + ox, uContactY - 0.06), 0.0, 1.0);
                vec2 sUv2 = clamp(vec2(uv.x + ox, uContactY - 0.16), 0.0, 1.0);
                vec4 c1 = evalCrystalLit(sUv1, lightDir, pCol, sCol);
                vec4 c2 = evalCrystalLit(sUv2, lightDir, pCol, sCol);
                castCol += (c1.rgb * c1.a * 0.65 + c2.rgb * c2.a * 0.35) * gw;
                castWeight += (c1.a * 0.65 + c2.a * 0.35) * gw;
            }

            vec3 floorAdd = vec3(0.0);
            if (castWeight > 0.01) {
                float floorEnergy = clamp(castWeight * 0.24, 0.0, 0.72) * vProf * clamp(uIntensity, 0.0, 1.4);
                floorAdd += (castCol / max(castWeight, 0.001)) * floorEnergy * 0.52;
            }

            // Crisp mirrored reflection directly beneath contactY
            if (uv.y >= uContactY) {
                float dy = uv.y - uContactY;
                float srcY = uContactY - dy * 1.65;
                if (srcY > 0.15) {
                    float fall = pow(clamp(1.0 - dy / max(0.02, 1.0 - uContactY), 0.0, 1.0), 1.3);
                    vec4 mC = evalCrystalLit(vec2(uv.x, srcY), lightDir, pCol, sCol);
                    vec4 mL = evalCrystalLit(vec2(clamp(uv.x - 0.006, 0.0, 1.0), srcY), lightDir, pCol, sCol);
                    vec4 mR = evalCrystalLit(vec2(clamp(uv.x + 0.006, 0.0, 1.0), srcY), lightDir, pCol, sCol);
                    vec3 mRgb = (mC.rgb * mC.a * 0.5 + mL.rgb * mL.a * 0.25 + mR.rgb * mR.a * 0.25);
                    floorAdd += mRgb * fall * 0.58 * clamp(uIntensity, 0.0, 1.3);
                }
            }

            // Blend floor reflection naturally into the dark glossy floor without overwriting foreground crystal!
            float bgMask = 1.0 - clamp(crystalLit.a * 0.92, 0.0, 1.0);
            color += floorAdd * bgMask;
        }
    }

    // Apply optional wallpaper dimmer for desktop icon readability
    color *= (1.0 - clamp(uDimOpacity, 0.0, 0.70));
    fragColor = vec4(clamp(color, 0.0, 1.0), 1.0) * qt_Opacity;
}
