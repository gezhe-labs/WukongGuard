local collector = {}

-- Generic reflection probe only. Called exclusively through ExecuteInGameThread.
-- Position is diagnostic evidence; it does not establish task or gameplay semantics.
function collector.read()
    local snapshot = { phase = "unknown", capabilities = {}, facts = {}, events = {} }
    local controller = FindFirstOf("PlayerController")
    if not controller or not controller:IsValid() then return snapshot end
    local pawn = controller.Pawn
    if not pawn or not pawn:IsValid() then return snapshot end
    local position = pawn:K2_GetActorLocation()
    if position then
        snapshot.position = { x = position.X, y = position.Y, z = position.Z, unit = "centimeters" }
        snapshot.capabilities[#snapshot.capabilities + 1] = "position"
    end
    local world = pawn:GetWorld()
    if world and world:IsValid() then
        snapshot.region = world:GetFullName()
        snapshot.capabilities[#snapshot.capabilities + 1] = "region"
    end
    -- Keep phase unknown and task facts empty until a game-specific adapter is measured.
    return snapshot
end
return collector
