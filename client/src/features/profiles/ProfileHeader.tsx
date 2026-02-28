import {
  Avatar,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Grid2,
  IconButton,
  Menu,
  MenuItem,
  Typography,
} from "@mui/material";
import { useParams } from "react-router";
import { useProfile } from "../../lib/hooks/useProfile";
import { useEffect, useState } from "react";
import { ArrowDropDownIcon } from "@mui/x-date-pickers";
import ProfileEdit from "./ProfileEditForm";
import EditIcon from "@mui/icons-material/Edit";
export default function ProfileHeader() {
  const { id } = useParams();
  const { isCurrentUser, profile, updateFollowing } = useProfile(id);
  const [anchorEl, setAnchorEl] = useState<null | HTMLElement>(null);
  const [openModal, setOpenModal] = useState(false);
  const { userPosts, setFilter } = useProfile(id);

  const handleClose = () => {
    setAnchorEl(null);
  };

  const handleUnfollow = () => {
    updateFollowing.mutate();
    handleClose();
  };

  useEffect(() => {
    setFilter("future");
  }, [setFilter]);

  if (!profile) return null;

  return (
    <Grid2 size={14} container sx={{ p: 4 }} spacing={4}>
      <Avatar
        src={profile.imageUrl}
        alt={profile.displayName + "image"}
        sx={{ width: 150, height: 150 }}
      />
      <Grid2 container direction={"column"} spacing={2} size={8}>
        <Box display="flex" alignItems={"center"} gap={8}>
          <Typography sx={{ fontSize: "1.2rem" }}>
            {profile.displayName}
          </Typography>
          {isCurrentUser && (
            <IconButton
              sx={{
                marginLeft: "auto",
                padding: 0,
                alignSelf: "flex-start",
              }}
              color="inherit"
              onClick={() => setOpenModal(true)}
            >
              <EditIcon />
            </IconButton>
          )}
        </Box>

        <Grid2 spacing={4} container>
          <Box textAlign="center">
            {userPosts && (
              <>
                <Typography sx={{ fontSize: "1.2rem" }}>
                  <Box component="span" fontWeight="bold" mr={0.5}>
                    {userPosts.length}
                  </Box>
                  {userPosts.length === 1 ? "Post" : "Posts"}
                </Typography>
              </>
            )}
          </Box>

          <Box textAlign="center">
            <Typography sx={{ fontSize: "1.2rem" }}>
              <Box component="span" fontWeight="bold" mr={0.5}>
                {profile.followersCount}
              </Box>
              Followers
            </Typography>
          </Box>

          <Box textAlign="center">
            <Typography sx={{ fontSize: "1.2rem" }}>
              <Box component="span" fontWeight="bold" mr={0.5}>
                {profile.followingCount}
              </Box>
              Following
            </Typography>
          </Box>
        </Grid2>

        <Grid2 container flexDirection={"column"} spacing={4}>
          <Box>
            <Typography
              variant="body1"
              sx={{ whiteSpace: "pre-wrap", wordBreak: "break-word" }}
            >
              {(profile?.bio || "No description added yet").replace(/\n/g, "")}
            </Typography>
          </Box>
          {!isCurrentUser && (
            <>
              <Button
                onClick={(e) => {
                  if (profile.following) {
                    setAnchorEl(e.currentTarget);
                  } else {
                    updateFollowing.mutate();
                  }
                }}
                sx={{
                  width: "auto",
                  minWidth: "unset",
                  alignSelf: "flex-start",
                }}
                disabled={updateFollowing.isPending}
                variant="outlined"
                color="inherit"
                startIcon={profile.following ? <ArrowDropDownIcon /> : null}
              >
                {profile.following ? "Following" : "Follow"}
              </Button>

              <Menu
                anchorEl={anchorEl}
                open={Boolean(anchorEl)}
                onClose={() => setAnchorEl(null)}
              >
                <MenuItem
                  onClick={() => {
                    handleUnfollow();
                    setAnchorEl(null);
                  }}
                >
                  Unfollow
                </MenuItem>
              </Menu>
            </>
          )}
          <Dialog
            open={openModal}
            onClose={() => setOpenModal(false)}
            fullWidth
            maxWidth="md"
          >
            <DialogTitle>Edit Profile</DialogTitle>
            <DialogContent>
              <ProfileEdit setEditMode={() => setOpenModal(false)} />
            </DialogContent>
            <DialogActions>
              <Button onClick={() => setOpenModal(false)}>Close</Button>
            </DialogActions>
          </Dialog>
        </Grid2>
      </Grid2>
    </Grid2>
  );
}
