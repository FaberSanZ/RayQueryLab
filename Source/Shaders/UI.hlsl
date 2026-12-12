struct UIInstance
{
    float2 Position;
    float2 Size;
    float4 Color;
    float4 BorderColor;
    float4 CornerRadius;
    float BorderThickness;
    float4 GradientColor;
    float2 GradientDirection;
    uint GradientType;
    float4 ShadowColor;
    float2 ShadowOffset;
    float ShadowBlur;
    float ShadowSpread;
    float4 ClipRect;
    float4 InnerShadowColor;
    float2 InnerShadowOffset;
    float InnerShadowBlur;
    float InnerShadowSpread;    
    row_major float4x4 World;
};

StructuredBuffer<UIInstance> Instances : register(t0);

cbuffer UIConstants : register(b0)
{
    row_major float4x4 ViewProjection;
};

static const float2 Vertices[6] =
{
    float2(0, 0),
    float2(1, 0),
    float2(0, 1),
    float2(0, 1),
    float2(1, 0),
    float2(1, 1)
};

struct VSOutput
{
    float4 Position : SV_Position;
    float2 LocalPosition : TEXCOORD0;
    nointerpolation float2 HalfSize : TEXCOORD1;
    nointerpolation float4 CornerRadius : TEXCOORD2;
    nointerpolation float BorderThickness : TEXCOORD3;
    nointerpolation float4 Color : COLOR0;
    nointerpolation float4 BorderColor : COLOR1;
    nointerpolation float4 GradientColor : COLOR2;
    nointerpolation float2 GradientDirection : TEXCOORD4;
    nointerpolation uint GradientType : TEXCOORD5;
    nointerpolation float4 ShadowColor : COLOR3;
    nointerpolation float2 ShadowOffset : TEXCOORD6;
    nointerpolation float ShadowBlur : TEXCOORD7;
    nointerpolation float ShadowSpread : TEXCOORD8;
    nointerpolation float4 ClipRect : TEXCOORD9;
    nointerpolation float4 InnerShadowColor : COLOR4;
    nointerpolation float2 InnerShadowOffset : TEXCOORD10;
    nointerpolation float InnerShadowBlur : TEXCOORD11;
    nointerpolation float InnerShadowSpread : TEXCOORD12;
};

VSOutput VSMain(uint vertexID : SV_VertexID, uint instanceID : SV_InstanceID)
{
    UIInstance instance = Instances[instanceID];

    float2 halfSize = instance.Size * 0.5;
    float2 axisX = instance.World[0].xy;
    float2 axisY = instance.World[1].xy;

    float determinant = axisX.x * axisY.y - axisX.y * axisY.x;
    float inverseDeterminant = rcp(max(abs(determinant), 0.00001));

    float2 pixelPadding = float2(abs(axisY.y) + abs(axisY.x), abs(axisX.y) + abs(axisX.x)) * inverseDeterminant;
    float2 padding = clamp(pixelPadding, 1.0, 32.0);

    if (instance.ShadowColor.a > 0.0)
        padding += abs(instance.ShadowOffset) + instance.ShadowBlur + instance.ShadowSpread;

    float2 localPosition = (Vertices[vertexID] * 2.0 - 1.0) * (halfSize + padding);
    float2 position = instance.Position + halfSize + localPosition;
    float maxRadius = min(halfSize.x, halfSize.y);

    float4 worldPosition = mul(float4(position, 0.0, 1.0), instance.World);

    VSOutput output;
    output.Position = mul(worldPosition, ViewProjection);
    output.LocalPosition = localPosition;
    output.HalfSize = halfSize;
    output.CornerRadius = clamp(instance.CornerRadius, 0.0, maxRadius);
    output.BorderThickness = clamp(instance.BorderThickness, 0.0, maxRadius);
    output.Color = instance.Color;
    output.BorderColor = instance.BorderColor;
    output.GradientColor = instance.GradientColor;
    output.GradientDirection = instance.GradientDirection;
    output.GradientType = instance.GradientType;
    output.ShadowColor = instance.ShadowColor;
    output.ShadowOffset = instance.ShadowOffset;
    output.ShadowBlur = instance.ShadowBlur;
    output.ShadowSpread = instance.ShadowSpread;
    output.ClipRect = instance.ClipRect;
    output.InnerShadowColor = instance.InnerShadowColor;
    output.InnerShadowOffset = instance.InnerShadowOffset;
    output.InnerShadowBlur = instance.InnerShadowBlur;
    output.InnerShadowSpread = instance.InnerShadowSpread;

    return output;
}

float SDRectangle(float2 position, float2 halfSize, float4 cornerRadius)
{
    float2 radii = position.y < 0.0 ? cornerRadius.xy : cornerRadius.wz;
    float radius = position.x < 0.0 ? radii.x : radii.y;

    float2 q = abs(position) - halfSize + radius;

    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
}

float LinearGradient(float2 position, float2 halfSize, float2 direction)
{
    float projection = dot(position, direction);
    float extent = dot(halfSize, abs(direction));

    return saturate(0.5 + 0.5 * projection / max(extent, 0.0001));
}

float RadialGradient(float2 position, float2 halfSize)
{
    float2 normalized = position / max(halfSize, 0.0001);

    return saturate(length(normalized));
}

float AngularGradient(float2 position, float startAngleRadians)
{
    const float INV_TWO_PI = 0.15915494309189535;

    if (all(position == 0.0))
        return 0.0;

    float angle = atan2(position.x, -position.y);

    return frac((angle - startAngleRadians) * INV_TWO_PI);
}

float4 SoftShadow(VSOutput input)
{
    float2 position = input.LocalPosition - input.ShadowOffset;
    float distance = SDRectangle(position, input.HalfSize, input.CornerRadius) - input.ShadowSpread;
    float softness = max(input.ShadowBlur, 0.5);
    float coverage = 1.0 - smoothstep(-softness, softness, distance);
    float alpha = input.ShadowColor.a * coverage;

    return float4(input.ShadowColor.rgb * alpha, alpha);
}

float InnerShadowCoverage(VSOutput input)
{
    float2 position = input.LocalPosition - input.InnerShadowOffset;
    float distance = SDRectangle(position, input.HalfSize, input.CornerRadius);
    float softness = max(input.InnerShadowBlur, 0.5);

    distance += input.InnerShadowSpread + input.BorderThickness;

    return smoothstep(-softness, softness, distance);
}

float4 PSMain(VSOutput input) : SV_Target
{
    float distance = SDRectangle(input.LocalPosition, input.HalfSize, input.CornerRadius);
    float aa = max(fwidth(distance), 0.0001);

    if (any(input.Position.xy < input.ClipRect.xy) || any(input.Position.xy >= input.ClipRect.zw))
        discard;

    float outerCoverage = saturate(0.5 - distance / aa);
    float innerCoverage = saturate(0.5 - (distance + input.BorderThickness) / aa);

    if (input.BorderThickness >= min(input.HalfSize.x, input.HalfSize.y))
        innerCoverage = 0.0;

    float borderCoverage = outerCoverage - innerCoverage;

    float t;

    switch (input.GradientType)
    {
        case 1:
            t = RadialGradient(input.LocalPosition, input.HalfSize);
            break;

        case 2:
            t = AngularGradient(input.LocalPosition, input.GradientDirection.x);
            break;

        default:
            t = LinearGradient(input.LocalPosition, input.HalfSize, input.GradientDirection);
            break;
    }

    float4 startColor = float4(input.Color.rgb * input.Color.a, input.Color.a);
    float4 endColor = float4(input.GradientColor.rgb * input.GradientColor.a, input.GradientColor.a);

    float4 fill = lerp(startColor, endColor, t) * innerCoverage;

    if (input.InnerShadowColor.a > 0.0)
    {
        float coverage = InnerShadowCoverage(input);
        float strength = coverage * saturate(input.InnerShadowColor.a);

        fill.rgb = lerp(fill.rgb, input.InnerShadowColor.rgb * fill.a, strength);
    }

    float4 border = float4(input.BorderColor.rgb * input.BorderColor.a, input.BorderColor.a) * borderCoverage;

    float4 shape = fill + border;

    if (input.ShadowColor.a <= 0.0)
        return shape;

    float4 shadow = SoftShadow(input);

    return shape + shadow * (1.0 - shape.a);
}