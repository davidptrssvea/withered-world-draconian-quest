    cmp byte ptr [rcx+8], 0
    mov rbp, rdx
    mov rbx, rcx
    cmove esi, dword ptr [rcx+0x14]
    pushfq
    push rax
    push r9
    push r10
    push r11
    cmp dword ptr [rcx], 0
    jne done
    test esi, esi
    jz done
    test rdx, rdx
    jz done
    movabs r9, 0x1122334455667788
    mov r9, [r9]
    test r9, r9
    jz done
    mov r9, [r9+8]
    test r9, r9
    jz done
party:
    mov r10, [r9]
    test r10, r10
    jz done
    mov r10, [r10+0x20]
    test r10, r10
    jz done
    mov r11, [r10+0x10]
    mov r10, [r10+8]
    test r10, r10
    jz done
party_slot:
    cmp r10, r11
    jae enemy
    cmp rdx, [r10]
    je found_party
    add r10, 0x10
    jmp party_slot
found_party:
    movabs r9, 0x2233445566778899
    mov r11d, [r9+4]
    test esi, esi
    jg heal
    and r11d, 0x1ff
    cmp r11d, 100
    je done
    add r9, 8
    jmp scale
heal:
    shr r11d, 16
    and r11d, 0x7f
    cmp r11d, 100
    je done
    add r9, 16
    jmp scale
enemy:
    test esi, esi
    jg done
    movabs rax, 0x2233445566778899
    mov r11d, [rax+4]
    shr r11d, 9
    and r11d, 0x7f
    cmp r11d, 100
    je done
    mov r10, [r9+8]
    test r10, r10
    jz done
    mov r10, [r10+0x20]
    test r10, r10
    jz done
    mov r11, [r10+0x10]
    mov r10, [r10+8]
    test r10, r10
    jz done
enemy_slot:
    cmp r10, r11
    jae done
    cmp rdx, [r10]
    je found_enemy
    add r10, 0x10
    jmp enemy_slot
found_enemy:
    lea r9, [rax+12]
    mov r11d, [rax+4]
    shr r11d, 9
    and r11d, 0x7f
scale:
    push rdx
    movsxd rax, esi
    test rax, rax
    jns magnitude
    neg rax
magnitude:
    imul rax, r11
    add rax, 50
    xor edx, edx
    mov r11d, 100
    div r11
    mov r11d, 2147483647
    cmp rax, r11
    cmova rax, r11
    pop rdx
    test esi, esi
    jg set_healing
    test eax, eax
    jnz damage_magnitude
    mov eax, 1
damage_magnitude:
    mov dword ptr [rcx+0x14], eax
    cmp eax, dword ptr [r14+8]
    jl survives
    mov word ptr [rcx+4], 0x0101
    jmp set_damage
survives:
    mov word ptr [rcx+4], 0
set_damage:
    neg eax
    jmp applied
set_healing:
    mov dword ptr [rcx+0x14], eax
applied:
    mov esi, eax
    lock inc dword ptr [r9]
done:
    pop r11
    pop r10
    pop r9
    pop rax
    popfq
    jmp qword ptr [rip]
