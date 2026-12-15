cbuffer RenderSettings : register(b0)
{
    uint RenderMode;
    float WireWidth;
    uint ShadowMapIndex;
    uint TLASIndex;
};

cbuffer GeometrySettings : register(b1)
{
    uint VertexBufferIndex;
};

cbuffer CameraSettings : register(b2)
{
    row_major float4x4 ViewProjection;
};

cbuffer TransformSettings : register(b3)
{
    row_major float4x4 World;
};

cbuffer LightSettings : register(b4)
{
    row_major float4x4 LightViewProjection;
};


cbuffer ReflectionSettings : register(b5)
{
    float3 CameraPosition;
    float CameraPadding;
};

struct Vertex
{
    float3 Position;
    float3 Color;
};

struct VertexOutput
{
    float4 Position : SV_Position;
    float3 WorldPosition : POSITION0;
    float3 Color : COLOR0;
};

VertexOutput VSMain(uint vertexID : SV_VertexID)
{
    StructuredBuffer<Vertex> vertices = ResourceDescriptorHeap[VertexBufferIndex];
    Vertex vertex = vertices[vertexID];

    float4 worldPosition = mul(float4(vertex.Position, 1.0f), World);

    VertexOutput output;
    output.Position = mul(worldPosition, ViewProjection);
    output.WorldPosition = worldPosition.xyz;
    output.Color = vertex.Color;

    return output;
}

float GetShadowVisibility(float3 worldPosition)
{
    float4 lightClip = mul(float4(worldPosition, 1.0f), LightViewProjection);
    float3 lightNdc = lightClip.xyz / lightClip.w;

    float2 uv = lightNdc.xy * float2(0.5f, -0.5f) + 0.5f;

    if (any(uv < 0.0f) || any(uv >= 1.0f) || lightNdc.z < 0.0f || lightNdc.z > 1.0f)
        return 1.0f;

    Texture2D<float> shadowMap = ResourceDescriptorHeap[ShadowMapIndex];

    uint width, height;
    shadowMap.GetDimensions(width, height);

    int2 texel = int2(uv * float2(width, height));

    float storedDepth = shadowMap.Load(int3(texel, 0));
    float bias = 0.0005f;

    return lightNdc.z - bias <= storedDepth ? 1.0f : 0.0f;
}

float3 GetGeometricNormal(float3 position, bool frontFace)
{
    float3 normal = cross(ddy(position), ddx(position));
    normal *= rsqrt(max(dot(normal, normal), 1e-20f));

    return frontFace ? -normal : normal;
}

float GetWireframe(float3 bary)
{
    float3 dx = ddx(bary);
    float3 dy = ddy(bary);
    float3 gradient = max(sqrt(dx * dx + dy * dy), 0.000001f);
    float3 distance = bary / gradient;

    float edge = min(distance.x, min(distance.y, distance.z));

    return 1.0f - smoothstep(max(0.0f, WireWidth - 0.5f), WireWidth + 0.5f, edge);
}


float GetRayQueryVisibility(float3 position, float3 normal, float3 lightDirection)
{
    RaytracingAccelerationStructure scene = ResourceDescriptorHeap[TLASIndex];

    RayDesc ray;
    ray.Origin = position + normal * 0.001f;
    ray.Direction = lightDirection;
    ray.TMin = 0.001f;
    ray.TMax = 100.0f;

    RayQuery<RAY_FLAG_FORCE_OPAQUE | RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH | RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES> query;

    query.TraceRayInline(scene, RAY_FLAG_NONE, 0xFF, ray);

    while (query.Proceed()) {}

    return query.CommittedStatus() == COMMITTED_TRIANGLE_HIT ? 0.0f : 1.0f;
}



float3 GetEnvironmentColor(float3 direction)
{
    float t = saturate(direction.y * 0.5f + 0.5f);

    float3 horizon = float3(0.15f, 0.19f, 0.25f);
    float3 sky = float3(0.35f, 0.55f, 0.85f);

    return lerp(horizon, sky, t);
}

float3 TraceReflection(float3 position, float3 normal, float3 direction)
{
    RaytracingAccelerationStructure scene = ResourceDescriptorHeap[TLASIndex];

    RayDesc ray;
    ray.Origin = position + normal * 0.002f;
    ray.Direction = direction;
    ray.TMin = 0.001f;
    ray.TMax = 100.0f;

    RayQuery<RAY_FLAG_FORCE_OPAQUE | RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES> query;

    query.TraceRayInline(scene, RAY_FLAG_NONE, 0xFF, ray);

    while (query.Proceed()) {}

    if (query.CommittedStatus() != COMMITTED_TRIANGLE_HIT)
        return GetEnvironmentColor(direction);

    uint instanceID = query.CommittedInstanceID();
    uint primitiveID = query.CommittedPrimitiveIndex();

    float2 bary = query.CommittedTriangleBarycentrics();
    float3 weights = float3(1.0f - bary.x - bary.y, bary.x, bary.y);

    StructuredBuffer<Vertex> vertices = ResourceDescriptorHeap[VertexBufferIndex];
    StructuredBuffer<uint> indices = ResourceDescriptorHeap[20];

    uint indexOffset = instanceID == 1 ? 36 : 0;
    uint triangleOffset = indexOffset + primitiveID * 3;

    Vertex v0 = vertices[indices[triangleOffset]];
    Vertex v1 = vertices[indices[triangleOffset + 1]];
    Vertex v2 = vertices[indices[triangleOffset + 2]];

    float3 hitColor = v0.Color * weights.x + v1.Color * weights.y + v2.Color * weights.z;

    float3x4 objectToWorld = query.CommittedObjectToWorld3x4();

    float3 p0 = mul(objectToWorld, float4(v0.Position, 1.0f));
    float3 p1 = mul(objectToWorld, float4(v1.Position, 1.0f));
    float3 p2 = mul(objectToWorld, float4(v2.Position, 1.0f));

    float3 hitNormal = normalize(cross(p1 - p0, p2 - p0));

    if (dot(hitNormal, direction) > 0.0f)
        hitNormal = -hitNormal;

    float3 lightDirection = normalize(float3(-0.5f, 1.0f, 0.4f));

    float diffuse = saturate(dot(hitNormal, lightDirection));

    return hitColor * (0.2f + diffuse * 0.8f);
}

float4 PSRayQuery(VertexOutput input, bool frontFace : SV_IsFrontFace) : SV_Target0
{
    float3 normal = GetGeometricNormal(input.WorldPosition, frontFace);
    float3 viewDirection = normalize(CameraPosition - input.WorldPosition);

    if (dot(normal, viewDirection) < 0.0f)
        normal = -normal;

    float3 lightDirection = normalize(float3(-0.5f, 1.0f, 0.4f));

    float diffuse = saturate(dot(normal, lightDirection));
    float visibility = 1.0f;

    if (diffuse > 0.0f)
        visibility = GetRayQueryVisibility(input.WorldPosition, normal, lightDirection);

    float3 litColor = input.Color * (0.2f + diffuse * 0.8f * visibility);

    if (RenderMode == 15)
    {
        float3 reflectedDirection = reflect(-viewDirection, normal);
        float3 reflectedColor = TraceReflection(input.WorldPosition, normal, reflectedDirection);

        float NoV = saturate(dot(normal, viewDirection));
        float fresnel = 0.04f + 0.96f * pow(1.0f - NoV, 5.0f);

        float reflectivity = saturate(0.65f + fresnel * 0.35f);

        litColor = lerp(litColor, reflectedColor, reflectivity);
    }

    return float4(litColor, 1.0f);
}




float4 PSMain(VertexOutput input, noperspective float3 bary : SV_Barycentrics, bool frontFace : SV_IsFrontFace) : SV_Target0
{
    float3 normal = GetGeometricNormal(input.WorldPosition, frontFace);
    float3 lightDirection = normalize(float3(-0.5f, 1.0f, 0.4f));

    float ambient = 0.2f;
    float diffuse = saturate(dot(normal, lightDirection));
    float visibility = 1.0f;

    if (RenderMode == 6 && diffuse > 0.0f)
        visibility = GetShadowVisibility(input.WorldPosition);

    float3 litColor = input.Color * (ambient + diffuse * 0.8f * visibility);

    if (RenderMode == 0 || RenderMode == 6)
        return float4(litColor, 1.0f);

    if (RenderMode == 1)
        return float4(floor(saturate(bary) * 8.0f) / 8.0f, 1.0f);

    if (RenderMode == 4)
        return float4(normal * 0.5f + 0.5f, 1.0f);

    if (RenderMode == 5)
        return float4(input.Color, 1.0f);

    float wire = GetWireframe(bary);
    float3 wireColor = float3(0.3f, 1.0f, 0.8f);

    if (RenderMode == 2)
        return float4(lerp(float3(0.05f, 0.15f, 0.30f), wireColor, wire), 1.0f);

    return float4(lerp(litColor, wireColor, wire), 1.0f);
}