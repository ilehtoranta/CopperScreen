local field = 0

local function debugger(command)
    uae_write_config('dbg "' .. command .. '"')
end

function on_uae_vsync()
    field = field + 1
    if field == 1 then
        debugger('v -1')
    elseif field == 2 then
        uae_log('Raster reset probe steady-state refresh reference\n')
        debugger('Vl 1 2 0')
        uae_write_config('SPC_QUIT 1')
    end
end
