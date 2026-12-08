-- WinUAE 6.1 beta 25 capture for prepare_native.py --mode super-sprites.
-- The guest has already performed the CLXDAT reads and committed this record.
local field = 0
local marker = {0x4543, 0x5343, 0x4c58, 0x3031} -- ECSCLX01
local result_bytes = 16 * 4

local function capture_results()
    local found
    for address = 0, 0x200000 - #marker * 2 - result_bytes, 2 do
        if uae_peek_u16(address) == marker[1]
                and uae_peek_u16(address + 2) == marker[2]
                and uae_peek_u16(address + 4) == marker[3]
                and uae_peek_u16(address + 6) == marker[4] then
            assert(not found, 'duplicate ECSCLX01 result')
            found = address
        end
    end
    assert(found, 'guest has not completed the ECS sprite probe')
    local output = assert(io.open('clxdat.bin', 'wb'))
    for offset = 0, #marker * 2 + result_bytes - 2, 2 do
        local word = uae_peek_u16(found + offset)
        output:write(string.char(math.floor(word / 256), word % 256))
    end
    assert(output:close())
end

function on_uae_vsync()
    field = field + 1
    if field == 1200 then
        capture_results()
        uae_write_config('SPC_SCREENSHOT 1')
        uae_write_config('SPC_SCREENSHOT 0')
    end
    if field == 1203 then uae_write_config('SPC_QUIT 1') end
end
