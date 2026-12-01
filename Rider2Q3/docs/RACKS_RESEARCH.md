DiGiCo stage racks - I/O configuration research (2026-12-01)
Sources: digico.biz product pages + official PDF data sheets/user guides (downloaded and text-extracted). "[search-summary]" = taken from a search-result summary of a page I could not fetch directly (HTTP 403).

=== SD-RACK (also covers "SD-Rack 32-bit" / "SD-Rack Optocore") ===
- There is NO separate "32-bit SD-Rack" product. Same SD-Rack chassis; "32-bit" = SD 32-Bit Mic Pre-Amp and SD 32-bit DAC cards, which fit the SD-Rack ("Fully compatible with our industry leading 32bit SD cards"). Optocore is an optional interface (HMA/OpticalCon/ST, upgrade to SingleMode); product codes X-SD-RACK (MADI only), X-SD-RACK-O (HMA optics).
- Card slots: 14 ("14 card module slots (7 input and 7 output)"). "The first 7 slots shall be for input cards and the last 7 shall be for output cards."
- Slot rule (user guide): "Output modules must be installed in Output slots, while Input and I/O modules must be installed in Input slots. The rack can be fitted with up to 7 input or I/O modules and 7 output modules (less where I/O modules fitted)". So slots 1-7 = input-type (input or bidirectional I/O cards), slots 8-14 = output-only cards.
- Fixed I/O: none found (all I/O is card based; MADI/Optocore/word clock/USB are connectivity only).
- Budget: max 56 inputs and 56 outputs (7x8 each). MADI: at 48k redundant MADI main/aux; at 96k both MADI ports carry all 56 in/out. Split output card N (input slot 1-7) maps to output slot 8-14.
- Cards that fit (data sheet): 32-Bit Mic Pre / 32-Bit DAC / ADC / DAC / AES I/O XLR / AES I/O BNC / AES Input / AES Output / AES42 / Dante / ADAT / SDI I/O / Aviom / Blanking Plate. All "carry eight channels" except Aviom (16 outputs, occupies 2 slots per user guide).
- Dante card in SD-Rack: [search-summary of TN277] usable only in slots 1-7 (not 8-14); on MiNi/Nano any slot.
- Sources: https://digico.biz/racks/sd-rack  | https://digico.biz/wp-content/uploads/2018/11/DiGiCo-SD-Rack-Data-Sheet-web.pdf | https://digico.biz/wp-content/uploads/2020/08/SD_Rack_User_B.pdf (sections "Input / Output Slots", "Rack Module Inputs and Outputs", 1.4) | TN277 https://support.digico.biz/hc/en-gb/articles/22606077803537-SD-Rack-Dante-Module-TN277

=== SD-MINI RACK (SD-MiNi) ===
- Card slots: 4. "Each slot can be filled with either an input or an output card" (every slot is either-direction; no fixed in/out split).
- Fixed I/O: none found.
- Budget: with digital cards "a maximum of 32 inputs and 32 outputs" (each slot = 8 ch in and out for bidirectional digital cards). With analogue cards: "32 inputs or 32 outputs (or any combination thereof in banks of eight, e.g. 8 inputs and 24 outputs)" - i.e. analogue slots are all-input or all-output per 8-ch bank, total 4 banks. Data sheet also says "up to 32 inputs and 32 outputs" overall.
- Cards: same SD I/O modules as SD-Rack (32-Bit Mic Pre / 32-Bit DAC / ADC / DAC / AES I/O XLR / AES I/O BNC / AES In / AES Out / AES42 / Dante / ADAT / SDI I/O / Aviom / blanking plate). MADI standard, Optocore optional. 4U. Codes X-SDRM-MADI, X-SDRM-OP.
- Sources: https://digico.biz/racks/sd-mini-rack/ | https://digico.biz/wp-content/uploads/2020/08/DiGiCo-SD-MINI-Rack-Data-Sheet.pdf
- Note: the rule is the per-bank (8 ch) analogue in-or-out rule above, plus bidirectional digital cards give both.

=== SD-NANO RACK ===
- Card slots: 2, each "either an input or an output card".
- Fixed I/O: none found.
- Budget: digital cards max 16 in + 16 out; analogue "16 inputs or 16 outputs (or 8 inputs and 8 outputs)". Optocore only (no MADI): "only available as an optically connected rack".
- Cards: same list as SD-MiNi. 2U.
- Sources: https://digico.biz/racks/sd-nano-rack | https://digico.biz/wp-content/uploads/2020/08/DiGiCo-SD-NANO-Rack-Data-Sheet.pdf

=== D-RACK (X-D-RACK-1 / -2) ===
- Fixed I/O: 32 x XLR Mic/Line inputs (32 at 48 kHz, 28 at 96 kHz) and 8 x XLR line outputs, built in.
- Card slots: 1 output-only expansion slot ("1 Output expansion card slot for adding 8 outputs").
- Budget: 32 in, 8 out; 16 out with expansion card. At 96 kHz over MADI: first 28 inputs + all outputs. (Web page headline says "up to 32 inputs and 16 outputs at 96kHz", body/data sheet say 28 at 96k; data sheet is authoritative.)
- Cards: 8 ch Line Output, 8 ch AES Output, 16 ch Aviom (Aviom replaces the standard 8 line outputs too). Option: replace 8 mic/line inputs with 8 AES inputs. MADI RJ45; Optocore optional.
- Sources: https://digico.biz/racks/d-rack | https://digico.biz/wp-content/uploads/2020/08/DiGiCo-D-Rack-Data-Sheet.pdf

=== D2-RACK ===
- Fixed I/O: 48 x XLR inputs, configurable at purchase as 48 mic or 24 mic + 24 AES (12 XLR); 16 x XLR line outputs.
- Card slots: 2 output-only expansion slots.
- Budget: 48 in; 16 out, 32 out with both slots filled. Two MADI (BNC or RJ45); both needed at 96k.
- Cards: 8 ch Line Output, 8 ch AES Output, 16 ch Aviom (same list as D-Rack; web page says "three module options"). Aviom slot-usage (1 vs 2 slots) not found.
- Sources: https://digico.biz/racks/d2-rack | https://digico.biz/wp-content/uploads/2020/08/DiGiCo-D2-Rack-Data-Sheet.pdf

=== MQ-RACK (Quantum-era) ===
- Fixed I/O: 48 mic inputs; 20 line outputs + 4 XLR outputs switchable between analogue line and AES (= 24 analogue or 20+4 AES; "maximum of 28 output channels" per overview text, i.e. 4 AES sockets carry up to 8 AES ch). No card slots.
- Budget: 48 in / 24 out (the "28" figure counts the 4 AES sockets as stereo pairs = 8 ch).
- Dual BNC MADI; 6U.
- Sources: https://digico.biz/racks/mq-rack/ | https://digico.biz/wp-content/uploads/2021/02/DiGiCo-MQ-Rack-Data-Sheet.pdf | https://digico.biz/wp-content/uploads/2021/09/DQ_MQ-User-Guide-Issue-A.pdf

=== DQ-RACK (Dante version of the MQ-Rack) ===
- Same I/O as MQ-Rack: 48 mic in, 20 line out + 4 switchable line/AES out, no slots. Dante (2 EtherCON); uses DMI-DANTE64@96 on console.
- Sources: https://digico.biz/racks/dq-rack/ | https://digico.biz/wp-content/uploads/2021/02/DiGiCo-DQ-Rack-Data-Sheet.pdf

=== ORANGE BOX ===
- NOT a stage box: a 2U bidirectional format converter between two DMI cards. No mic preamps/fixed audio I/O. Slots: 2 x DMI slots, "up to 64 I/O per slot"; up to 64 in / 64 out. Does not take SD rack modules.
- Compatible DMI cards (data sheet): ADC / AES / Aviom / DAC / Dante / Dante64@96 / Hydra 2 / KLANG / MADI B / MADI C / ME / Opto / Waves. Routing between the cards is 1-to-1.
- Source: https://cdn.shopify.com/s/files/1/0290/4132/8221/files/digico-orange-box.pdf (DiGiCo Orange Box data sheet, found via digico.biz search results) | listed at https://digico.biz/interfaces/orange-box

=== OTHER ===
- "Little Mini Rack": not found as a product. "Little Red/Blue Box" (Little Boxes user guide, 2010) are CAT5e/MADI rack-sharing adapters, not racks. Old "MaDiRack / MiNiRack / DiGiRack" are mentioned only in that guide, no I/O specs.
- SD-RE Rack: redundant engine for SD10, not an I/O rack (https://digico.biz/racks/sd-re-rack/).
- 4REA4 components (A164/A168 etc.) listed on digico.biz racks-and-i-os: out of scope.

=== CARD TYPES (SD-I/O modules; hot swappable; SD-Rack/MiNi/Nano) ===
DiGiCo names (https://digico.biz/sd-i-o-modules/ ; 12 modules) and channels. Generic rule from SD-Rack user guide: "Each Rack Module carries eight channels"; I/O cards typically blocks of 8.
- 192kHz Mic/Line Input Card - 8 in (analogue, XLR) [user guide: "Analogue Mic/Line Input card (ADC)", 8 ch]
- SD 32-Bit Mic Pre-Amp - 8 mic/line in (XLR) [https://digico.biz/wp-content/uploads/2020/09/DiGiCo-32-Bit-Mic-Pre-Amp-Data-Sheet.pdf: SD-Rack / SD MINI / SD NANO / 4REA4]
- 192kHz Analogue Output Card - 8 out (DAC) [user guide]
- SD 32-bit DAC - 8 line out (channel count not stated on fetched pages; assumed same 8-ch format: NOT CONFIRMED)
- AES/EBU Input Card (XLR) - 8 ch (generic 8-ch rule; no card-specific page read)
- AES/EBU Output Card - 8 ch (same caveat)
- AES/EBU Input/Output Card (BNC) - 8 in/8 out (generic rule)
- AES/EBU Input/Output Card with bi-directional sample rate conversion - channel count not found
- AES-42 Input Card (digital mics) - input; 8 ch per generic rule, not card-confirmed
- ADAT Input/Output Card (optical) - 8 in / 8 out (48 kHz only) [search-summary of https://digico.biz/rackmodules/adat-input-output-card-with-optical-connections]
- Dante Input/Output Card - 8 in / 8 out [https://digico.biz/rackmodules/dante-input-output-card/]
- HD-SDI Card - "8 channel embed/de-embed I/O card on BNC" [user guide]
- Aviom card - 16 outputs, occupies 2 rack slots in SD-Rack (user guide); on D/D2 racks "16 ch Aviom" output expansion card. Not in the digico.biz 12-module list (data sheets still list Aviom as compatible).
- DMI cards (digico.biz/dmi-cards) are for consoles/Orange Box, not SD rack slots.
- Input-type cards (mic/line, AES in, AES42, I/O cards) must go in SD-Rack slots 1-7; output cards in 8-14. MiNi/Nano slots take either.
