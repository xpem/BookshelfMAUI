namespace Models
{
    public enum SyncStatus
    {
        Processing, Sleeping, ServerOff, Unauthorized,

        /// <summary>
        /// The server answered, but something could not be received, sent or stored. Tried again in the next cycle.
        /// </summary>
        Failed
    }
}
