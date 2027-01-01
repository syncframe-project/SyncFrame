#version 440
layout(location = 0) in vec2 qt_TexCoord0;
layout(location = 0) out vec4 fragColor;

layout(std140, binding = 0) uniform buf {
    mat4 qt_Matrix;
    float qt_Opacity;
    float uPad0;
    vec2 uTexelStep;
};

layout(binding = 1) uniform sampler2D srcTex;

void main() {
    // Smooth wide-kernel 9-tap separable Gaussian on 1/4-res shared backdrop -> ~48px creamy Frosty Glass blur!
    vec2 uv = qt_TexCoord0;
    vec2 s = uTexelStep;

    vec3 sum = texture(srcTex, uv).rgb * 0.204164;
    sum += texture(srcTex, clamp(uv + s * 1.407333, 0.002, 0.998)).rgb * 0.304005;
    sum += texture(srcTex, clamp(uv - s * 1.407333, 0.002, 0.998)).rgb * 0.304005;
    sum += texture(srcTex, clamp(uv + s * 3.294215, 0.002, 0.998)).rgb * 0.093913;
    sum += texture(srcTex, clamp(uv - s * 3.294215, 0.002, 0.998)).rgb * 0.093913;

    fragColor = vec4(clamp(sum, 0.0, 1.0), 1.0) * qt_Opacity;
}
