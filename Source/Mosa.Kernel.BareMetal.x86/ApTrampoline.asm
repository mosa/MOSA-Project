BITS 16
ORG 0

%define IDT_OFFSET 512
%define IDT_ENTRIES 256
%if IDT_OFFSET + IDT_ENTRIES * 8 > 4096
	%error Private IDT exceeds the trampoline page
%endif

start:
	cli
	cld

	xor eax, eax
	mov ax, cs
	shl eax, 4
	mov ebx, eax
	mov [cs:far_jump], eax
	add dword [cs:far_jump], protected_entry
	mov word [cs:far_jump + 4], 0x08

	mov eax, ebx
	add eax, gdt
	mov [cs:gdt_descriptor + 2], eax
	o32 lgdt [cs:gdt_descriptor]

	mov eax, cr0
	or eax, 1
	mov cr0, eax
	o32 jmp far [cs:far_jump]

BITS 32
protected_entry:
	mov ax, 0x10
	mov ds, ax
	mov es, ax
	mov ss, ax

	mov esi, 0xABCD1234
	cmp dword [esi], 0x41504D32
	jne ap_failed
	cmp dword [esi + 4], 1
	jne ap_failed

	mov eax, [esi + 12]
	test eax, eax
	jz ap_failed
	test eax, 0xFFF
	jnz ap_failed
	mov edx, [esi + 16]
	test edx, edx
	jz ap_failed
	mov ecx, [esi + 20]
	cmp ecx, edx
	jbe ap_failed
	mov esp, [esi + 20]

	; All vectors quarantine this processor; the IDT lives in its private trampoline page.
	lea edi, [ebx + IDT_OFFSET]
	lea edx, [ebx + ap_exception]
	mov eax, edx
	and eax, 0xFFFF
	or eax, 0x00080000
	and edx, 0xFFFF0000
	or edx, 0x00008E00
	mov ecx, IDT_ENTRIES
.install_idt:
	stosd
	xchg eax, edx
	stosd
	xchg eax, edx
	loop .install_idt
	lea edx, [ebx + IDT_OFFSET]
	mov [ebx + idt_descriptor + 2], edx
	lidt [ebx + idt_descriptor]

	xor eax, eax
	cpuid
	cmp eax, 1
	jb ap_failed
	mov eax, 1
	cpuid
	mov eax, edx
	and eax, (1 << 5) | (1 << 9)
	cmp eax, (1 << 5) | (1 << 9)
	jne ap_failed

	; The APIC mapping uses PAT entry 3 (PCD=1, PWT=1), which must be uncacheable.
	bt edx, 16
	jnc .check_apic_base
	mov ecx, 0x277
	rdmsr
	shr eax, 24
	test al, al
	jnz ap_failed
.check_apic_base:
	mov ecx, 0x1B
	rdmsr
	test edx, edx
	jnz ap_failed
	mov ecx, eax
	and ecx, 0xC00
	cmp ecx, 0x800
	jne ap_failed
	and eax, 0xFFFFF000
	cmp eax, [esi + 28]
	jne ap_failed

	mov eax, cr4
	test eax, 1 << 5
	jnz ap_failed
	mov eax, [esi + 12]
	mov cr3, eax

	mov eax, cr0
	or eax, 0x80000000
	mov cr0, eax

	mov eax, [esi + 28]
	cmp eax, 0xF0000000
	jb ap_failed

	mov eax, [esi + 8]
	cmp eax, [esi + 32]
	jne ap_failed

	mov eax, [esi + 28]
	mov eax, [eax + 0x20]
	shr eax, 24
	cmp eax, [esi + 8]
	jne ap_failed

	mov eax, [esi + 44]
	test eax, eax
	jz .topology_complete
	push esi
	call eax
	pop esi
.topology_complete:
	xor eax, eax
	mov edx, 4
	lock cmpxchg [esi + 24], edx
	jne ap_rejected

ap_park:
	cli
	cmp dword [esi + 24], -1
	je ap_rejected
	mov eax, [esi + 40]
	test eax, eax
	jz ap_halt
	mov esp, [esi + 20]
	call eax
	jmp ap_failed
ap_halt:
	pause
	jmp ap_park

ap_rejected:
	mov dword [esi + 24], 0xFFFFFFFE
	cli
.rejected_halt:
	hlt
	jmp .rejected_halt

ap_exception:
ap_failed:
	cli
	or dword [esi + 24], -1
.failed_halt:
	hlt
	jmp .failed_halt

align 8
gdt:
	dq 0
	dw 0xFFFF, 0x0000
	db 0x00, 0x9A, 0xCF, 0x00
	dw 0xFFFF, 0x0000
	db 0x00, 0x92, 0xCF, 0x00
gdt_end:

gdt_descriptor:
	dw gdt_end - gdt - 1
	dd 0

idt_descriptor:
	dw IDT_ENTRIES * 8 - 1
	dd 0

far_jump:
	dd 0
	dw 0

times 512 - ($ - $$) db 0
