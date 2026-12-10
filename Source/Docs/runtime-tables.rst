###################
MOSA runtime tables
###################

This diagram represents the internal runtime tables within the MOSA virtual machine:

.. graphviz:: mosa-runtime-tables.dot

Table Definitions
-----------------

.. csv-table::
   :header: "Internal String Object"
   :widths: 200

	Pointer to Method Table
	String Length
	Unicode String

.. csv-table::
   :header: "Assembly Table"
   :widths: 200

	Number of Assemblies
	Pointer to Assembly 1..N

.. csv-table::
   :header: "Assembly"
   :widths: 200

	Pointer to Assembly Name
	Pointer to Custom Attributes
	Flags: IsReflectionOnly
	Number of Types
	Pointer to Type Definition 1..N

.. csv-table::
   :header: "Type Definition"
   :widths: 200

	Pointer to Typeame
	Pointer to Custom Attributes
	Type Code & Attributes
	Type Size (array types: size of one element)
	Pointer to Assembly
	Pointer to Parent Type
	Pointer to Declaring Type
	Pointer to Element Type
	Pointer to Default Constructor Method
	Pointer to Properties Table
	Pointer to Fields Table
	Pointer to Interface Slot Table
	Pointer to Interface Bitmap
	Number of Methods
	Pointer to Method 1..N
	Pointer to Method Definition 1..N

.. csv-table::
   :header: "Fields Table"
   :widths: 200

	Number of Fields
	Pointer to Field Definition 1..N

.. csv-table::
   :header: "Field Definition"
   :widths: 200

	Pointer to Fieldame
	Pointer to Custom Attributes
	Field Attributes
	Pointer to Field Type
	Address
	Offset / Size

.. csv-table::
   :header: "Properties Table"
   :widths: 200

	Number of Properties
	Pointer to Property Definition 1..N

.. csv-table::
   :header: "Property Definition"
   :widths: 200

	Pointer to Propertyame
	Pointer to Custom Attributes
	Property Attributes
	Pointer to Property Type
	Pointer to Getter Method Definition
	Pointer to Setter Method Defiinition

.. csv-table::
   :header: "Method Lookup Table"
   :widths: 200

	Number of Methods
	Pointer to Method (Starting Address)
	Method Size
	Pointer to Method Definition

.. csv-table::
   :header: "Protected Region Table"
   :widths: 200

	Number of Regions
	Pointer to Protected Region Definition 1..N

.. csv-table::
   :header: "Protected Region Definition"
   :widths: 200

	Region Start
	Region End
	Region Handler
	Exception Handler Type
	Pointer to Exception Type

.. csv-table::
   :header: "Interface Slot Table"
   :widths: 200

	Number of Interface Method Tables
	Pointer to Interface Method Table 1..N

.. csv-table::
   :header: "Interface Method Table"
   :widths: 200

	Pointer to Interface Type
	Number of Methods
	Pointer to Method Definition 1..N

.. csv-table::
   :header: "Method Definition"
   :widths: 200

	Pointer to Methodame
	Pointer to Custom Attributes
	Method Attributes
	Local & Parameter Stack Size
	Pointer to Method
	Pointer to Return Type Definition
	Pointer to Protected Region Table
	Pointer to Method GC Data
	Number of Parameters
	Pointer to Parameter Definition 1..N

.. csv-table::
   :header: "Property Definition"
   :widths: 200

	Pointer to Parameterame
	Pointer to Custom Attributes
	Parameter Attributes
	Pointer to Parameter Type

.. csv-table::
   :header: "Custom Attributes Table"
   :widths: 200

	Number of Attributes
	Pointer to Custom Attribute 1..N

.. csv-table::
   :header: "Custom Attribute"
   :widths: 200

	Pointer to Attribute Type
	Pointer to Constructor Method
	Number of Arguments
	Pointer to Argument 1..N

.. csv-table::
   :header: "Custom Attribute Argument"
   :widths: 200

	Pointer to Argumentame
	Is Argument a Field
	Pointer to Argument Type
	Argument Size
	Argument

.. csv-table::
   :header: "Method GC Data"
   :widths: 200

	Pointer to SafePoint Table
	Pointer to Method GC Stack Data

.. csv-table::
   :header: "Method GC Stack Data"
   :widths: 200

	Number of Method GC Stack Entries
	Method GC Stack Entry 1..N (stored inline, in order)

.. csv-table::
   :header: "Method GC Stack Entry"
   :widths: 200

	Stack Offset (signed, relative to the stack frame register)
	Type (1=Object/0=Managed Pointer)
	Number of Live Ranges (currently always 1)
	Live Ranges 1..N
	. Address Offset (method-relative)
	. Address Range (length in bytes)

.. csv-table::
   :header: "Method SafePoint Table"
   :widths: 200

	Number of SafePoints
	SafePoint 1..N
	. Address Offset
	. Address Range
	. CPU Registers Bitmap (32 bit)
	. Type Bitmap (32 bit, 1=Object/0=Managed Pointer)
	. Breakpoint Indicator

.. csv-table::
   :header: "Static Root Table (<$>StaticRootTable)"
   :widths: 200

	Number of Roots
	Root 1..N
	. Address of the slot holding the reference (native pointer)
	. Type (1=Object/0=Managed Pointer, native word)

Reference-typed and managed-pointer static fields are stored in a pointer-sized ``$static$`` symbol; value-type statics are
stored in the field symbol and contribute one root per reference word. Fields that are never accessed are omitted.

.. csv-table::
   :header: "GC Poll Site Table (<$>GCPollSiteTable)"
   :widths: 200

	Number of poll sites (native word)
	Poll instruction addresses 1..N (native pointers)

GC safe point polling
---------------------

Methods not marked ``[NoSafePoint]`` (directly or on their declaring type) have polls inserted at prologues and loop backedges
on supported architectures. On x86/x64 the poll is ``test [0x1000], reg`` (``GCPoll``), a read of page 1; page 0 stays reserved
for null references. The x86 handler recognizes a poll only while a stop is requested, for a supervisor non-present read fault
at exactly 0x1000, and when the saved instruction address occurs in the poll site table. Other page faults follow normal handling.
If the interrupted context had interrupts enabled (EFLAGS.IF = 1) the thread parks; otherwise the 6-byte poll is skipped and
the context must not be considered stopped. Code on the fault path, the platform plugs and the collector itself must be
``[NoSafePoint]``. Methods that must not allocate managed memory can be marked ``[NoManagedAllocation]`` (marker only).

The scheduler exposes its thread slots and their lifecycle statuses for inspection. A parked thread retains the original x86
poll-fault frame separately from the scheduler's nested interrupt frame; the poll context is valid only while the stop is active
and the thread is parked. The request owner is identified as the coordinator and only that thread can release the stop.
These observations are not an atomic snapshot, and identifying the coordinator does not capture its mutator roots.

The parked-thread count is not an all-mutator barrier: the coordinator, sleeping threads, interrupt-disabled regions and scheduler
transitions have not yet been accounted for. Page-table changes invalidate only the local CPU's translation, and repeated-stop
races still require scheduler integration. These mechanisms must not be used to authorize collection until those gaps are closed.

The prologue also zero-initializes every reference word of non-parameter stack slots before the first safe point, so the stack
map never exposes uninitialized stack garbage.

